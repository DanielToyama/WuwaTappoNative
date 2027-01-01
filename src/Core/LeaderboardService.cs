using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using WuwatappoNative.Assets;

namespace WuwatappoNative.Core;

internal enum LeaderboardEnrollmentState
{
    Unknown,
    None,
    Active,
    Hidden,
}

/// <summary>
/// 社区排行榜客户端：匿名 HTTP、双 UID 身份、月度开箱账本、频控与本地缓存。
/// 默认使用 tappoHang 自建服务；服务器不可达时降级为本地统计。
/// 绝不上报官方 token/Cuid/设备号。
/// </summary>
internal sealed class LeaderboardService : IDisposable
{
    internal const string DefaultApiUrl = "https://p.danieluu.top:39000/tappo/api/leaderboard";

    readonly Settings _cfg;
    readonly Catalog _catalog;
    readonly Func<CancellationToken, Task<JsonArray>> _bagLoader;
    readonly Func<long> _totalConsume;
    readonly HttpClient _http;
    readonly SemaphoreSlim _gate = new(1, 1);
    bool _disposed;
    LeaderboardCollectionSnapshot _collectionCache;
    string _collectionCacheKey = "";
    long _collectionCacheAtMs;
    const long CollectionCacheMs = 60 * 1000L;
    string _serverSeasonId = "";
    long _serverSeasonResetMs;
    double _serverPriorMean = LeaderboardPolicy.DefaultPriorMean;
    long _serverConfigAtMs;
    string _serverConfigRegion = "";
    string _consentProbeKey = "";
    long _consentProbeAtMs;
    // 上赛季结算是已结束赛季的固化快照：按身份缓存规范化后的响应，30 分钟内重复打开不再请求。
    string _lastSeasonCacheKey = "";
    string _lastSeasonPayload = "";
    long _lastSeasonFetchedAtMs;
    const long ServerConfigTtlMs = 10 * 60 * 1000L;

    internal LeaderboardService(
        Settings cfg, Catalog catalog,
        Func<CancellationToken, Task<JsonArray>> bagLoader, Func<long> totalConsume,
        HttpMessageHandler handler = null)
    {
        _cfg = cfg ?? throw new ArgumentNullException(nameof(cfg));
        _catalog = catalog;
        _bagLoader = bagLoader;
        _totalConsume = totalConsume ?? (() => 0);
        HttpMessageHandler effective = handler ?? new HttpClientHandler { UseCookies = false };
        _http = new HttpClient(effective, disposeHandler: handler == null)
        {
            Timeout = TimeSpan.FromSeconds(10),
        };
        // 服务端协议要求 Daniel_Lin/WuwatappoNative/... 作为前缀；.NET 的 UA 校验不接受两个斜杠和 + 元数据，原样写入。
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", ClientUserAgent());
    }

    internal LeaderboardIdentity Identity => LeaderboardIdentity.From(_cfg);
    internal string EffectiveConsent => LeaderboardPolicy.EffectiveConsent(_cfg, Identity);
    internal bool EffectivePaused => LeaderboardPolicy.EffectivePaused(_cfg, Identity);
    internal bool Configured => !string.IsNullOrWhiteSpace(_cfg.LeaderboardApiUrl);

    internal object BootPayload()
    {
        var identity = Identity;
        var account = LeaderboardStore.LoadAccount(identity.Key);
        return new
        {
            consent = EffectiveConsent ?? "",
            consentVersion = LeaderboardPolicy.ConsentVersion,
            configured = Configured,
            paused = EffectivePaused,
            canParticipate = identity.CanParticipate,
            region = identity.Region,
            nickname = identity.DisplayName,
            maskedUid = identity.MaskedGameUid,
            season = !string.IsNullOrEmpty(_serverSeasonId)
                ? _serverSeasonId : LeaderboardPolicy.SeasonId(CurrentSeasonTime()),
            risk = account.Risk ?? "",
        };
    }

    /// <summary>
    /// 登录后自动恢复排行榜授权：优先询问 /v1/me/status，服务端记录该身份已参与时直接恢复；
    /// 旧服务端没有该接口时，退回“本地已有 token + 公开榜单出现自己”的推断。
    /// 已明确同意/拒绝时绝不自动改写。
    /// </summary>
    internal async Task<bool> TryInferConsentAsync(CancellationToken cancellationToken = default)
    {
        if (!Configured) return false;
        var identity = Identity;
        if (!identity.CanParticipate) return false;
        // declined 与 accepted 都尊重用户原选择，绝不自动改写。
        if (!string.IsNullOrEmpty(EffectiveConsent)) return false;
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (string.Equals(_consentProbeKey, identity.Key, StringComparison.Ordinal)
            && nowMs - _consentProbeAtMs < 10 * 60 * 1000L)
            return false;
        _consentProbeKey = identity.Key;
        _consentProbeAtMs = nowMs;

        try
        {
            var probe = await ProbeEnrollmentAsync(identity, cancellationToken);
            if (probe == LeaderboardEnrollmentState.Active)
            {
                _cfg.LeaderboardConsent = LeaderboardPolicy.AcceptedConsent;
                _cfg.LeaderboardConsentScope = identity.Key;
                _cfg.LeaderboardPaused = false;
                _cfg.LeaderboardPausedScope = identity.Key;
                ConfigStore.Save(_cfg);
                Log.Info("排行榜授权已按服务端状态自动恢复 key=" + identity.Key, "leaderboard");
                // 立即补一次同步：领取/恢复 token，并把服务端已有数据带回页面。
                await SyncAsync(force: false, board: "luck",
                    includeLocalInResult: false, cancellationToken: cancellationToken);
                return true;
            }
            if (probe == LeaderboardEnrollmentState.Hidden)
            {
                _cfg.LeaderboardConsent = LeaderboardPolicy.DeclinedConsent;
                _cfg.LeaderboardConsentScope = identity.Key;
                _cfg.LeaderboardPaused = false;
                _cfg.LeaderboardPausedScope = identity.Key;
                ConfigStore.Save(_cfg);
                var hiddenAccount = LeaderboardStore.LoadAccount(identity.Key);
                hiddenAccount.Rejoin = true;
                LeaderboardStore.SaveAccount(hiddenAccount);
                Log.Info("排行榜条目已在服务端隐藏，等待用户重新启用 key=" + identity.Key, "leaderboard");
                return true;
            }
            if (probe == LeaderboardEnrollmentState.None) return false;
        }
        catch (Exception ex)
        {
            Log.Debug("排行榜状态查询失败 " + ex.GetType().Name, "leaderboard");
        }

        // 兼容旧服务端：只有该身份已有排行榜 token 时，才用公开榜单的 self 推断。
        var account = LeaderboardStore.LoadAccount(identity.Key);
        if (string.IsNullOrEmpty(account.Token)) return false;
        try
        {
            await EnsureServerConfigAsync(identity, cancellationToken);
            var (season, _) = CurrentSeason(identity);
            string url = "v1/boards?board=luck"
                + "&region=" + Uri.EscapeDataString(identity.Region)
                + "&seasonId=" + Uri.EscapeDataString(season)
                + "&limit=1";
            using var request = new HttpRequestMessage(HttpMethod.Get, Resolve(url));
            MarkClientSchema(request);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", account.Token);
            using var response = await _http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return false;
            string body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (JsonNode.Parse(body) is not JsonObject obj || !AcceptsSchema(obj["schema"]))
                return false;
            if (obj["self"] is not JsonObject self) return false;
            // self 存在且确实有排名/箱数，才说明该身份已经在公开榜单里。
            if (ReadLong(self["rank"]) <= 0 && ReadLong(self["chestCount"]) <= 0) return false;
            _cfg.LeaderboardConsent = LeaderboardPolicy.AcceptedConsent;
            _cfg.LeaderboardConsentScope = identity.Key;
            ConfigStore.Save(_cfg);
            Log.Info("排行榜授权已按公开数据自动恢复 key=" + identity.Key, "leaderboard");
            return true;
        }
        catch (Exception ex)
        {
            Log.Debug("排行榜授权推断失败 " + ex.GetType().Name, "leaderboard");
            return false;
        }
    }

    /// <summary>
    /// 查询服务端是否已记录该身份参与排行榜。用于换机/重装/重新登录后的授权恢复。
    /// 旧服务端未实现该接口时返回 Unknown，调用方回退到 token + 公开榜单推断。
    /// </summary>
    async Task<LeaderboardEnrollmentState> ProbeEnrollmentAsync(
        LeaderboardIdentity identity, CancellationToken cancellationToken)
    {
        var payload = new JsonObject
        {
            ["schema"] = 1,
            ["region"] = identity.Region,
            ["tappoUserId"] = identity.TappoUserId,
            ["gameUid"] = identity.GameUid,
            ["clientVersion"] = ClientVersion(),
            ["nonce"] = Guid.NewGuid().ToString("N"),
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, Resolve("v1/me/status"))
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        MarkClientSchema(request);
        var account = LeaderboardStore.LoadAccount(identity.Key);
        if (!string.IsNullOrEmpty(account.Token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", account.Token);
        using var response = await _http.SendAsync(request, cancellationToken);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed)
            return LeaderboardEnrollmentState.Unknown;
        if (!response.IsSuccessStatusCode) return LeaderboardEnrollmentState.Unknown;
        string body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (JsonNode.Parse(body) is not JsonObject obj || !AcceptsSchema(obj["schema"]))
            return LeaderboardEnrollmentState.Unknown;
        string state = ReadString(obj["state"]).Trim().ToLowerInvariant();
        return state switch
        {
            "active" => LeaderboardEnrollmentState.Active,
            "hidden" => LeaderboardEnrollmentState.Hidden,
            "none" => LeaderboardEnrollmentState.None,
            _ => LeaderboardEnrollmentState.Unknown,
        };
    }

    async Task<LeaderboardCollectionSnapshot> LoadCollectionAsync(
        LeaderboardIdentity identity, bool force, CancellationToken cancellationToken)
    {
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (!force && _collectionCache != null
            && _collectionCacheKey == identity.Key
            && nowMs - _collectionCacheAtMs < CollectionCacheMs)
            return _collectionCache;
        var bag = await _bagLoader(cancellationToken);
        var snapshot = CollectionSnapshotBuilder.Build(bag, _catalog);
        _collectionCache = snapshot;
        _collectionCacheKey = identity.Key;
        _collectionCacheAtMs = nowMs;
        return snapshot;
    }

    /// <summary>
    /// 赛季必须由服务端下发：不同区服/时区在月初不能各按本机时间切账本。
    /// /v1/config 失败时回退本地月份，不阻塞页面。
    /// </summary>
    async Task EnsureServerConfigAsync(LeaderboardIdentity identity, CancellationToken cancellationToken)
    {
        if (!Configured) return;
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (_serverConfigRegion == identity.Region && nowMs - _serverConfigAtMs < ServerConfigTtlMs)
            return;
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get, Resolve("v1/config?region=" + Uri.EscapeDataString(identity.Region)));
            MarkClientSchema(request);
            using var response = await _http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return;
            string body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (JsonNode.Parse(body) is not JsonObject obj || !AcceptsSchema(obj["schema"])) return;
            string season = ReadString(obj["seasonId"]);
            long reset = ReadLong(obj["seasonResetAtMs"]);
            double prior = ReadDouble(obj["luckPriorMean"]);
            _serverSeasonId = season;
            _serverSeasonResetMs = reset;
            if (prior > 0) _serverPriorMean = prior;
            _serverConfigAtMs = nowMs;
            _serverConfigRegion = identity.Region;
        }
        catch (Exception ex)
        {
            Log.Debug("排行榜配置读取失败 " + ex.GetType().Name, "leaderboard");
        }
    }

    (string Season, long ResetMs) CurrentSeason(LeaderboardIdentity identity)
    {
        string local = LeaderboardPolicy.SeasonId(CurrentSeasonTime());
        if (string.IsNullOrEmpty(_serverSeasonId)) return (local, 0);
        return (_serverSeasonId, _serverSeasonResetMs);
    }

    /// <summary>页面状态：本地统计 + 缓存的榜单。includeLocal 会读取官方背包，只在同意后调用。</summary>
    internal async Task<object> StatusAsync(
        string board, bool includeLocal, CancellationToken cancellationToken = default)
    {
        var identity = Identity;
        bool accepted = LeaderboardPolicy.IsAccepted(EffectiveConsent);
        if (accepted && Configured) await EnsureServerConfigAsync(identity, cancellationToken);
        var (season, resetMs) = CurrentSeason(identity);
        var account = LeaderboardStore.LoadAccount(identity.Key);
        object local = null;
        string localError = "";
        // 暂停只停止上传，本地统计仍需展示。
        if (includeLocal && accepted && identity.CanParticipate)
        {
            try
            {
                var snapshot = await LoadCollectionAsync(identity, force: false, cancellationToken);
                var events = AcquisitionLedgerStore.Events(identity, season, resetMs);
                var luck = LeaderboardPolicy.ComputeLuck(events, _serverPriorMean);
                local = new
                {
                    collection = CollectionPayload(snapshot),
                    luck = new
                    {
                        score = Math.Round(luck.Index, 0),
                        index = Math.Round(luck.Index, 0),
                        smoothed = Math.Round(luck.Smoothed, 2),
                        raw = Math.Round(luck.Raw, 2),
                        chestCount = luck.Count,
                        rarityCounts = new
                        {
                            common = luck.CommonCount,
                            uncommon = luck.UncommonCount,
                            rare = luck.RareCount,
                            epic = luck.EpicCount,
                        },
                        sampleTarget = LeaderboardPolicy.MinChests,
                        enough = luck.Count >= LeaderboardPolicy.MinChests,
                        season,
                    },
                };
            }
            catch (Exception ex)
            {
                localError = ex.Message;
                Log.Write("排行榜本地统计失败：" + ex.Message);
            }
        }

        var cache = LeaderboardStore.LoadBoard(BoardKey(identity.Region, NormalizeBoard(board), season));
        var boardNode = ParsePayload(cache.Payload);
        // 新版服务端直接下发 luckIndex；旧服务端用旧平滑分反推，避免升级期间页面空白。
        bool legacyLuck = AnnotateLuckIndex(boardNode, NormalizeBoard(board));
        if (legacyLuck) SortLuckEntries(boardNode);
        return new
        {
            consent = EffectiveConsent ?? "",
            consentVersion = LeaderboardPolicy.ConsentVersion,
            configured = Configured,
            paused = EffectivePaused,
            canParticipate = identity.CanParticipate,
            region = identity.Region,
            nickname = identity.DisplayName,
            maskedUid = identity.MaskedGameUid,
            season,
            risk = account.Risk ?? "",
            board = boardNode,
            boardFetchedAt = cache.FetchedAtMs,
            local,
            localError,
            rateLimited = IsSyncRateLimited(account, CurrentSeasonTime().ToUnixTimeMilliseconds(), force: false),
        };
    }

    /// <summary>拉取榜单；未配置服务端时直接返回本地状态。</summary>
    internal async Task<object> RefreshBoardAsync(
        string board, bool force, CancellationToken cancellationToken = default)
    {
        board = NormalizeBoard(board);
        var identity = Identity;
        if (!Configured || !LeaderboardPolicy.IsAccepted(EffectiveConsent) || !identity.CanParticipate)
            return await StatusAsync(board, includeLocal: true, cancellationToken);
        await EnsureServerConfigAsync(identity, cancellationToken);
        var (season, _) = CurrentSeason(identity);
        var now = CurrentSeasonTime();
        var cache = LeaderboardStore.LoadBoard(BoardKey(identity.Region, board, season));
        var account = LeaderboardStore.LoadAccount(identity.Key);
        bool hasToken = !string.IsNullOrEmpty(account.Token);
        bool cacheHasSelf = HasSelfPayload(cache.Payload);
        long nowMs = now.ToUnixTimeMilliseconds();
        long minGap = force ? LeaderboardPolicy.ManualRefreshMs : LeaderboardPolicy.BoardRefreshMs;
        if (!force && cache.FetchedAtMs > 0 && nowMs - cache.FetchedAtMs < minGap)
            return await StatusAsync(board, includeLocal: true, cancellationToken);
        // 旧缓存是匿名响应，不含 self；有 token 时即使刚刷新过也补一次，避免本地找不到自己的排名。
        if (force && cache.FetchedAtMs > 0 && nowMs - cache.FetchedAtMs < LeaderboardPolicy.ManualRefreshMs
            && (!hasToken || cacheHasSelf))
            return await StatusAsync(board, includeLocal: true, cancellationToken);

        try
        {
            string url = "v1/boards?board=" + Uri.EscapeDataString(board)
                + "&region=" + Uri.EscapeDataString(identity.Region)
                + "&seasonId=" + Uri.EscapeDataString(season)
                + "&limit=100";
            using var request = new HttpRequestMessage(HttpMethod.Get, Resolve(url));
            MarkClientSchema(request);
            if (hasToken) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", account.Token);
            if (!string.IsNullOrEmpty(cache.Etag)) request.Headers.TryAddWithoutValidation("If-None-Match", cache.Etag);
            using var response = await _http.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotModified && cache.Payload.Length > 0)
            {
                cache.FetchedAtMs = nowMs;
                LeaderboardStore.SaveBoard(cache);
            }
            else if (response.IsSuccessStatusCode)
            {
                string body = await response.Content.ReadAsStringAsync(cancellationToken);
                if (JsonNode.Parse(body) is JsonObject obj && AcceptsSchema(obj["schema"]))
                {
                    cache.Board = board;
                    cache.Region = identity.Region;
                    cache.Season = season;
                    cache.Etag = response.Headers.ETag?.ToString() ?? "";
                    cache.FetchedAtMs = nowMs;
                    cache.Payload = body;
                    LeaderboardStore.SaveBoard(cache);
                }
            }
            else
            {
                Log.Warn("排行榜刷新失败 status=" + (int)response.StatusCode, "leaderboard");
            }
        }
        catch (Exception ex)
        {
            Log.Warn("排行榜刷新异常 " + ex.GetType().Name + ": " + ex.Message, "leaderboard");
        }
        return await StatusAsync(board, includeLocal: true, cancellationToken);
    }

    /// <summary>
    /// 上赛季结算：服务端固化的上一赛季欧气榜（前 100、本人成绩、最欧/最非）。
    /// 榜单公开可匿名读取；带 token 时服务端额外返回 self。失败不抛给 UI，返回 ok=false 与 reason。
    /// </summary>
    internal async Task<object> LastSeasonBoardAsync(bool force, CancellationToken cancellationToken = default)
    {
        var identity = Identity;
        if (!Configured) return new { ok = false, reason = "not_configured" };
        if (!identity.CanParticipate) return new { ok = false, reason = "cannot_participate" };

        string cacheKey = identity.Region + "|" + identity.Key;
        long nowMs = CurrentSeasonTime().ToUnixTimeMilliseconds();
        if (!force && cacheKey == _lastSeasonCacheKey && _lastSeasonFetchedAtMs > 0
            && nowMs - _lastSeasonFetchedAtMs < LeaderboardPolicy.BoardRefreshMs
            && ParsePayload(_lastSeasonPayload) is JsonObject cached)
            return LastSeasonPayload(cached, _lastSeasonFetchedAtMs, fromCache: true);

        try
        {
            var account = LeaderboardStore.LoadAccount(identity.Key);
            string url = "v1/boards/last?region=" + Uri.EscapeDataString(identity.Region) + "&limit=100";
            using var request = new HttpRequestMessage(HttpMethod.Get, Resolve(url));
            MarkClientSchema(request);
            if (!string.IsNullOrEmpty(account.Token))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", account.Token);
            using var response = await _http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                // 404 多为旧版服务端尚未提供该接口，由前端提示“暂不支持”。
                Log.Warn("上赛季结算读取失败 status=" + (int)response.StatusCode, "leaderboard");
                return new { ok = false, reason = "http", status = (int)response.StatusCode };
            }
            string body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (JsonNode.Parse(body) is not JsonObject obj || !AcceptsSchema(obj["schema"]))
                return new { ok = false, reason = "invalid_response" };
            // 旧版服务端可能仍按旧平滑分下发；与本月榜单一致，本地补指数并按指数重排后再缓存。
            if (AnnotateLuckIndex(obj, "luck")) SortLuckEntries(obj);
            _lastSeasonCacheKey = cacheKey;
            _lastSeasonPayload = obj.ToJsonString();
            _lastSeasonFetchedAtMs = nowMs;
            return LastSeasonPayload(obj, nowMs, fromCache: false);
        }
        catch (Exception ex)
        {
            Log.Warn("上赛季结算读取异常 " + ex.GetType().Name + ": " + ex.Message, "leaderboard");
            return new { ok = false, reason = "network" };
        }
    }

    /// <summary>原样透传服务端响应（seasonId/total/entries/self/extremes/cached/snapshotAtMs 等），只补 ok 与取回时间。</summary>
    static JsonObject LastSeasonPayload(JsonObject obj, long fetchedAtMs, bool fromCache)
    {
        var payload = (JsonObject)obj.DeepClone();
        payload["ok"] = true;
        payload["fetchedAtMs"] = fetchedAtMs;
        payload["fromCache"] = fromCache;
        return payload;
    }

    /// <summary>上传当前收集快照与当月开箱事件。返回最新状态；失败不抛给 UI。</summary>
    internal async Task<object> SyncAsync(
        bool force, string board = "luck", bool includeLocalInResult = true,
        CancellationToken cancellationToken = default)
    {
        var identity = Identity;
        if (!LeaderboardPolicy.IsAccepted(EffectiveConsent))
            return await StatusAsync(NormalizeBoard(board), includeLocal: false, cancellationToken);
        if (!identity.CanParticipate)
            return await StatusAsync(NormalizeBoard(board), includeLocal: false, cancellationToken);
        if (EffectivePaused)
            return await StatusAsync(NormalizeBoard(board), includeLocal: includeLocalInResult, cancellationToken);
        if (!Configured)
            return await StatusAsync(NormalizeBoard(board), includeLocal: includeLocalInResult, cancellationToken);

        var now = CurrentSeasonTime();
        long nowMs = now.ToUnixTimeMilliseconds();

        LeaderboardAccountState account = null;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            // 账号状态必须在拿到单飞锁后再读：手动同步和自动同步并发时，避免旧 token/旧时间戳覆盖新状态。
            account = LeaderboardStore.LoadAccount(identity.Key);
            if (IsSyncRateLimited(account, nowMs, force))
            {
                account.Pending = true;
                LeaderboardStore.SaveAccount(account);
                return await StatusAsync(NormalizeBoard(board), includeLocal: includeLocalInResult, cancellationToken);
            }
            // 只有确定要真正上传时才拉服务端赛季配置，避免自动同步 tick 反复请求。
            await EnsureServerConfigAsync(identity, cancellationToken);
            var (season, resetMs) = CurrentSeason(identity);
            if (!EffectivePaused)
            {
                var snapshot = await LoadCollectionAsync(identity, force: true, cancellationToken);
                var events = AcquisitionLedgerStore.Events(identity, season, resetMs);
                // 退出后重新启用：请求服务端取消隐藏，并恢复该身份历史数据。
                var payload = BuildSyncPayload(identity, season, snapshot, events, rejoin: account.Rejoin);
                string payloadJson = payload.ToJsonString();
                HttpResponseMessage response = null;
                JsonObject obj = null;
                HttpStatusCode responseStatus = 0;
                try
                {
                    // 服务端 token 被轮换/本地丢失时，允许一次无 token 重试；
                    // 服务端会按双 UID + 冷却/IP 限制决定是否恢复，客户端不会无限循环。
                    for (int attempt = 0; attempt < 2; attempt++)
                    {
                        using var request = new HttpRequestMessage(HttpMethod.Post, Resolve("v1/sync"))
                        {
                            Content = new StringContent(payloadJson, Encoding.UTF8, "application/json"),
                        };
                        MarkClientSchema(request);
                        if (!string.IsNullOrEmpty(account.Token))
                            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", account.Token);
                        response?.Dispose();
                        response = await _http.SendAsync(request, cancellationToken);
                        responseStatus = response.StatusCode;
                        string body = await response.Content.ReadAsStringAsync(cancellationToken);
                        obj = JsonNode.Parse(body) as JsonObject;
                        if (response.StatusCode == HttpStatusCode.Unauthorized
                            && attempt == 0 && !string.IsNullOrEmpty(account.Token))
                        {
                            account.Token = "";
                            LeaderboardStore.SaveAccount(account);
                            continue;
                        }
                        break;
                    }
                }
                finally { response?.Dispose(); }
                account.LastAttemptMs = nowMs;
                if (response != null && (int)responseStatus >= 200 && (int)responseStatus <= 299
                    && obj != null && AcceptsSchema(obj["schema"]))
                {
                    string token = ReadString(obj["token"]);
                    if (!string.IsNullOrEmpty(token)) account.Token = token;
                    account.LastSyncMs = nowMs;
                    account.Failures = 0;
                    account.Pending = false;
                    account.Rejoin = false;
                    account.Risk = ReadString(obj["risk"]);
                    if (account.AcceptedDay != now.ToString("yyyy-MM-dd"))
                    {
                        account.AcceptedDay = now.ToString("yyyy-MM-dd");
                        account.AcceptedCount = 0;
                    }
                    account.AcceptedCount++;
                    SaveBoardFromSync(obj, identity, season);
                    Log.Info(
                        "排行榜同步完成 season=" + ReadString(obj["seasonId"])
                        + " accepted=" + ReadLong(obj["acceptedEvents"])
                        + " ignored=" + ReadLong(obj["ignoredEvents"])
                        + " dropped=" + ReadLong(obj["droppedEvents"])
                        + " risk=" + account.Risk,
                        "leaderboard");
                }
                else
                {
                    account.Failures++;
                    string errReason = obj != null ? ReadString(obj["reason"]) : "";
                    string errMessage = obj != null ? ReadString(obj["message"]) : "";
                    if (responseStatus == HttpStatusCode.Conflict)
                        account.Risk = "identity_conflict";
                    else if (responseStatus == (HttpStatusCode)429)
                    {
                        if (string.Equals(errReason, "risk_pending", StringComparison.OrdinalIgnoreCase))
                            account.Risk = "risk_pending";
                        else if (string.Equals(account.Risk, "risk_pending", StringComparison.OrdinalIgnoreCase))
                            account.Risk = "";
                    }
                    else if (responseStatus == HttpStatusCode.Unauthorized
                        && string.Equals(errReason, "token_required", StringComparison.OrdinalIgnoreCase)
                        && errMessage.StartsWith("token recovery", StringComparison.OrdinalIgnoreCase))
                    {
                        // 换设备/恢复授权被限流或服务端关闭恢复：单独标记，界面给出明确提示而不是笼统同步失败。
                        account.Risk = errMessage.IndexOf("disabled", StringComparison.OrdinalIgnoreCase) >= 0
                            ? "token_recovery_disabled"
                            : "token_recovery_limited";
                    }
                    else
                        account.Risk = "sync_failed";
                    account.Pending = true;
                    Log.Warn("排行榜同步失败 status=" + (int)responseStatus
                        + (string.IsNullOrEmpty(errReason) ? "" : " reason=" + errReason)
                        + (string.IsNullOrEmpty(errMessage) ? "" : " message=" + errMessage), "leaderboard");
                }
                LeaderboardStore.SaveAccount(account);
            }
        }
        catch (Exception ex)
        {
            if (account != null)
            {
                account.Failures++;
                account.LastAttemptMs = nowMs;
                account.Pending = true;
                account.Risk = "sync_failed";
                LeaderboardStore.SaveAccount(account);
            }
            Log.Warn("排行榜同步异常 " + ex.GetType().Name + ": " + ex.Message, "leaderboard");
        }
        finally
        {
            _gate.Release();
        }
        return await StatusAsync(NormalizeBoard(board), includeLocal: includeLocalInResult, cancellationToken);
    }

    internal async Task<object> WithdrawAsync(CancellationToken cancellationToken = default)
    {
        var identity = Identity;
        var account = LeaderboardStore.LoadAccount(identity.Key);
        if (Configured && !string.IsNullOrEmpty(account.Token))
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, Resolve("v1/withdraw"));
                MarkClientSchema(request);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", account.Token);
                using var response = await _http.SendAsync(request, cancellationToken);
                _ = response.StatusCode;
            }
            catch (Exception ex)
            {
                Log.Warn("排行榜退出请求失败 " + ex.GetType().Name + ": " + ex.Message, "leaderboard");
            }
        }
        // 退出时保留排行榜 token：服务端 withdraw 只隐藏条目、不吊销设备 token。
        // 用户重新启用时可以直接用原 token 恢复，避免再走 token 恢复冷却/限流。
        var existing = LeaderboardStore.LoadAccount(identity.Key);
        LeaderboardStore.SaveAccount(new LeaderboardAccountState
        {
            Key = identity.Key,
            Token = existing.Token,
            Rejoin = true,
        });
        LeaderboardStore.ClearBoards(identity.Region);
        AcquisitionLedgerStore.Clear(identity);
        _collectionCache = null;
        _collectionCacheKey = "";
        return new { ok = true };
    }

    /// <summary>开箱成功后记账；未同意/暂停/无游戏角色时不写。返回账本事件 ID（未记录时为空）。</summary>
    internal string RecordChest(string source, long assetId, string type, string rarity, long clickConsume, long nowMs)
    {
        if (!LeaderboardPolicy.IsAccepted(EffectiveConsent)) return "";
        var identity = Identity;
        if (!identity.CanParticipate) return "";
        return AcquisitionLedgerStore.Record(identity, source, assetId, type, rarity, clickConsume, nowMs);
    }

    /// <summary>测试/诊断：构造提交 JSON，断言不包含官方 token/Cuid 等字段。</summary>
    internal JsonObject BuildSyncPayload(
        LeaderboardIdentity identity, string season, LeaderboardCollectionSnapshot snapshot,
        IReadOnlyList<AcquisitionEvent> events, bool rejoin = false)
    {
        var ids = new JsonArray();
        foreach (long id in snapshot.AssetIds) ids.Add(id);
        var eventArray = new JsonArray();
        foreach (var item in events)
        {
            eventArray.Add(new JsonObject
            {
                ["id"] = item.Id,
                ["tsMs"] = item.TsMs,
                ["source"] = item.Source,
                ["assetId"] = item.AssetId,
                ["type"] = item.Type,
                ["rarity"] = LeaderboardPolicy.NormalizeRarity(item.Rarity),
                ["clickConsume"] = item.ClickConsume,
            });
        }
        var payload = new JsonObject
        {
            ["schema"] = 1,
            ["seasonId"] = season,
            ["tappoUserId"] = identity.TappoUserId,
            ["gameUid"] = identity.GameUid,
            ["region"] = identity.Region,
            ["nickname"] = LeaderboardPolicy.NormalizeDisplayName(identity.DisplayName),
            ["totalClickConsume"] = _totalConsume(),
            ["clientVersion"] = ClientVersion(),
            ["clientSchema"] = LeaderboardPolicy.ClientSchemaVersion,
            ["consentVersion"] = LeaderboardPolicy.ConsentVersion,
            ["nonce"] = Guid.NewGuid().ToString("N"),
            ["luck"] = new JsonObject
            {
                ["chestCount"] = events.Count,
                ["events"] = eventArray,
            },
        };
        // 仅手动同步或明确重新参与时附带 rejoin，避免自动同步覆盖管理员的隐藏操作。
        if (rejoin) payload["rejoin"] = true;
        // 背包拉取偶发失败或为空时不上报空 collection，避免覆盖服务端已有收集快照或触发 collection_cleared 误报。
        if (ids.Count > 0)
        {
            payload["collection"] = new JsonObject
            {
                ["assetIds"] = ids,
                ["catalogVersion"] = snapshot.CatalogVersion,
            };
        }
        return payload;
    }

    static object CollectionPayload(LeaderboardCollectionSnapshot snapshot)
    {
        var stats = snapshot.Stats;
        return new
        {
            percent = Math.Round(stats.Percent, 2),
            ownedCount = stats.OwnedCount,
            totalCount = stats.TotalCount,
            ownedWeight = Math.Round(stats.OwnedWeight, 2),
            totalWeight = Math.Round(stats.TotalWeight, 2),
            types = stats.Types.ToDictionary(
                pair => pair.Key,
                pair => new
                {
                    percent = Math.Round(pair.Value.Percent, 2),
                    ownedCount = pair.Value.OwnedCount,
                    totalCount = pair.Value.TotalCount,
                }),
            rarities = stats.Rarities.ToDictionary(
                pair => pair.Key,
                pair => new
                {
                    ownedCount = pair.Value.OwnedCount,
                    totalCount = pair.Value.TotalCount,
                }),
        };
    }

    bool IsSyncRateLimited(LeaderboardAccountState state, long nowMs, bool force)
    {
        if (state == null) return false;
        if (state.AcceptedDay == DateTimeOffset.FromUnixTimeMilliseconds(nowMs).ToLocalTime().ToString("yyyy-MM-dd")
            && state.AcceptedCount >= LeaderboardPolicy.MaxAcceptedPerDay)
            return true;
        long gap = force ? LeaderboardPolicy.ManualRefreshMs : LeaderboardPolicy.SyncIntervalMs;
        return state.LastAttemptMs > 0 && nowMs - state.LastAttemptMs < gap;
    }

    void SaveBoardFromSync(JsonObject response, LeaderboardIdentity identity, string season)
    {
        if (response["boards"] is not JsonObject boards) return;
        var rootSelf = response["self"] as JsonObject;
        foreach (var pair in boards)
        {
            if (pair.Value is not JsonObject board) continue;
            string name = NormalizeBoard(pair.Key);
            // 同步响应把本人数据放在顶层 self，榜单对象里可能没有 self；
            // 不合并的话，同步成功后页面仍会显示“未知排名”。
            var payload = (JsonObject)board.DeepClone();
            if (payload["schema"] == null && response["schema"] is JsonNode schema)
                payload["schema"] = schema.DeepClone();
            if (rootSelf != null && payload["self"] == null)
            {
                var self = (JsonObject)rootSelf.DeepClone();
                if (name == "luck")
                {
                    if (self["score"] == null && self["luckScore"] is JsonNode luckScore)
                        self["score"] = luckScore.DeepClone();
                    if (self["luckIndex"] == null && self["luckScore"] is JsonNode luckIndex)
                        self["luckIndex"] = luckIndex.DeepClone();
                }
                else if (self["score"] == null && self["collectionPercent"] is JsonNode collectionPercent)
                {
                    self["score"] = collectionPercent.DeepClone();
                }
                payload["self"] = self;
            }
            var cache = new LeaderboardBoardCache
            {
                Key = BoardKey(identity.Region, name, season),
                Board = name,
                Region = identity.Region,
                Season = season,
                Etag = ReadString(payload["etag"]),
                FetchedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                Payload = payload.ToJsonString(),
            };
            LeaderboardStore.SaveBoard(cache);
        }
    }

    Uri Resolve(string relative)
    {
        string baseUrl = _cfg.LeaderboardApiUrl.TrimEnd('/') + "/";
        return new Uri(new Uri(baseUrl, UriKind.Absolute), relative);
    }

    static JsonNode ParsePayload(string payload)
    {
        if (string.IsNullOrWhiteSpace(payload)) return null;
        try { return JsonNode.Parse(payload); } catch { return null; }
    }

    static bool HasSelfPayload(string payload) => ParsePayload(payload) is JsonObject obj && obj["self"] is JsonObject;

    static string BoardKey(string region, string board, string season) => region + ":" + board + ":" + season;

    static string NormalizeBoard(string board) => string.Equals(board, "collection", StringComparison.OrdinalIgnoreCase)
        ? "collection" : "luck";

    static DateTimeOffset CurrentSeasonTime() => DateTimeOffset.Now;

    static void MarkClientSchema(HttpRequestMessage request)
    {
        request.Headers.TryAddWithoutValidation(
            "X-Wuwa-Schema", LeaderboardPolicy.ClientSchemaVersion.ToString());
    }

    static string ClientVersion()
    {
        var assembly = typeof(LeaderboardService).Assembly;
        string info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return string.IsNullOrWhiteSpace(info)
            ? assembly.GetName().Version?.ToString() ?? "0" : info;
    }

    static string ClientUserAgent() => AppUserAgent.Native;

    /// <summary>给旧服务端的榜单补 luckIndex；返回 true 表示列表仍是旧排序，需要客户端重排。</summary>
    static bool AnnotateLuckIndex(JsonNode node, string board)
    {
        if (board != "luck" || node is not JsonObject root) return false;
        double priorMean = ReadDouble(root["priorMean"]);
        if (priorMean <= 0) priorMean = LeaderboardPolicy.BaselineMean;
        bool newSchema = ReadLong(root["schema"]) >= 2;
        bool legacy = false;
        if (root["entries"] is JsonArray entries)
        {
            foreach (var item in entries)
                legacy |= AnnotateLuckEntry(item as JsonObject, priorMean, newSchema);
        }
        legacy |= AnnotateLuckEntry(root["self"] as JsonObject, priorMean, newSchema);
        return legacy;
    }

    static bool AnnotateLuckEntry(JsonObject entry, double priorMean, bool newSchema)
    {
        if (entry == null) return false;
        // 新版服务端直接下发 luckIndex。
        if (entry["luckIndex"] is JsonValue) return false;
        int n = (int)ReadLong(entry["chestCount"]);
        double score = ReadDouble(entry["score"]);
        if (n <= 0 || score <= 0)
        {
            entry["luckIndex"] = JsonValue.Create(0);
            return true;
        }
        // 新版 schema 的 score 已经是 0–100 指数；旧版是每箱权重（约 1–6）。
        if (newSchema || score > 10)
        {
            entry["luckIndex"] = JsonValue.Create(Math.Round(Math.Clamp(score, 0, 100), 0));
            return false;
        }
        const int K = 20;
        double sum = score * (n + K) - priorMean * K;
        entry["luckIndex"] = JsonValue.Create(Math.Round(LeaderboardPolicy.ComputeLuckIndex(n, sum), 0));
        entry["rawAverage"] = JsonValue.Create(Math.Round(sum / n, 2));
        return true;
    }

    /// <summary>旧服务端按旧平滑分排序；客户端按新指数重排可见列表（可能缺少 100 名之外的玩家）。</summary>
    static void SortLuckEntries(JsonNode node)
    {
        if (node is not JsonObject root || root["entries"] is not JsonArray entries) return;
        var sorted = entries
            .Select(item => item as JsonObject)
            .Where(item => item != null)
            .OrderByDescending(item => ReadDouble(item["luckIndex"]))
            .ThenByDescending(item => ReadLong(item["chestCount"]))
            .ToList();
        entries.Clear();
        for (int i = 0; i < sorted.Count; i++)
        {
            sorted[i]["rank"] = JsonValue.Create(i + 1);
            entries.Add(sorted[i]);
        }
    }

    /// <summary>同时接受 v1 与 v2 响应；新字段缺失时由本地换算。</summary>
    static bool AcceptsSchema(JsonNode schemaNode)
    {
        long schema = ReadLong(schemaNode);
        return schema is >= 1 and <= LeaderboardPolicy.ClientSchemaVersion;
    }

    static long ReadLong(JsonNode node)
    {
        try
        {
            if (node is JsonValue value)
            {
                if (value.TryGetValue<long>(out long l)) return l;
                if (value.TryGetValue<int>(out int i)) return i;
                if (value.TryGetValue<string>(out string s) && long.TryParse(s, out long parsed)) return parsed;
            }
        }
        catch { }
        return 0;
    }

    static string ReadString(JsonNode node)
    {
        try { return node is JsonValue value && value.TryGetValue<string>(out string s) ? s ?? "" : ""; }
        catch { return ""; }
    }

    static double ReadDouble(JsonNode node)
    {
        try
        {
            if (node is JsonValue value)
            {
                if (value.TryGetValue<double>(out double d)) return d;
                if (value.TryGetValue<long>(out long l)) return l;
                if (value.TryGetValue<string>(out string s)
                    && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
                    return parsed;
            }
        }
        catch { }
        return 0;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _gate.Dispose();
        _http.Dispose();
    }
}
