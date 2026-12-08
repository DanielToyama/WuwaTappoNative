using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using WuwatappoNative.Net;

namespace WuwatappoNative.Core;

/// <summary>
/// ServerChan / 通用 Webhook 生命周期与开箱推送。
/// 发送 start / exit / chest / ping 事件；不读取官方 token、Cuid、设备号，也不执行外部脚本。
/// </summary>
internal sealed class ServerChanService : IDisposable
{
    internal const string ClientName = "WuwaTappoNative";
    internal const int DefaultTimeoutMs = 3000;
    const int MaxUrlLength = 2048;

    readonly HttpClient _http;
    readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    readonly object _stateGate = new();
    CancellationTokenSource _startCts;

    /// <summary>账号是否可用；未登录（含游客）时跳过自动推送，手动测试不受影响。</summary>
    internal Func<bool> AccountActive { get; set; }

    internal ServerChanService(HttpMessageHandler handler = null)
    {
        HttpMessageHandler effective = handler ?? new HttpClientHandler { UseCookies = false };
        _http = new HttpClient(effective, disposeHandler: handler == null)
        {
            Timeout = TimeSpan.FromSeconds(10),
        };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", AppUserAgent.Native);
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
    }

    internal object BootPayload()
    {
        var state = ServerChanStore.Load();
        string url = TryReadUrl(state, out _);
        return new
        {
            enabled = state.Enabled,
            hasUrl = !string.IsNullOrEmpty(url),
            maskedUrl = MaskUrl(url),
            notifyOnStart = state.NotifyOnStart,
            notifyOnExit = state.NotifyOnExit,
            notifyOnChest = state.NotifyOnChest,
            regionScope = state.RegionScope,
            lastStatus = state.LastStatus,
            lastDetail = state.LastDetail,
            lastError = state.LastError,
            lastAttemptMs = state.LastAttemptMs,
            lastSuccessMs = state.LastSuccessMs,
        };
    }

    internal object Save(string url, bool enabled, bool notifyOnStart, bool notifyOnExit, bool notifyOnChest, string regionScope)
    {
        string text = (url ?? "").Trim();
        var state = ServerChanStore.Load();
        if (text.Length > 0)
        {
            if (!TryValidateTemplate(text, out string error))
                throw new InvalidOperationException(error);
            state.UrlProtected = Dpapi.Protect(text);
        }
        else if (string.IsNullOrEmpty(state.UrlProtected))
        {
            throw new InvalidOperationException("请填写 Webhook 地址");
        }
        state.Enabled = enabled;
        state.NotifyOnStart = notifyOnStart;
        state.NotifyOnExit = notifyOnExit;
        state.NotifyOnChest = notifyOnChest;
        state.RegionScope = ServerChanStore.NormalizeScope(regionScope);
        if (!ServerChanStore.Save(state))
            throw new InvalidOperationException("推送配置保存失败");
        return BootPayload();
    }

    internal object Clear()
    {
        lock (_stateGate)
        {
            var state = ServerChanStore.Load();
            state.Enabled = false;
            state.UrlProtected = "";
            state.LastStatus = "";
            state.LastDetail = "";
            state.LastError = "";
            state.LastAttemptMs = 0;
            state.LastSuccessMs = 0;
            ServerChanStore.Save(state);
        }
        return BootPayload();
    }

    internal async Task<object> TestAsync(CancellationToken cancellationToken = default)
    {
        var state = ServerChanStore.Load();
        string url = TryReadUrl(state, out string error);
        if (string.IsNullOrEmpty(url))
            return Fail(url, "ping", string.IsNullOrEmpty(error) ? "未配置 Webhook 地址" : error);
        var result = await SendAsync(url, "ping", CurrentRegion(), 0, DefaultTimeoutMs, cancellationToken);
        RecordResult(result);
        return result;
    }

    internal async Task<object> NotifyStartAsync(string region, CancellationToken cancellationToken = default)
    {
        var state = ServerChanStore.Load();
        if (!ShouldSend(state, region, "start", out string reason))
            return Skipped("start", reason);
        string url = TryReadUrl(state, out string urlError);
        if (string.IsNullOrEmpty(url)) return Fail(url, "start", urlError);

        await _lifecycleGate.WaitAsync(cancellationToken);
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(DefaultTimeoutMs);
            _startCts = cts;
            var result = await SendAsync(url, "start", region, 0, DefaultTimeoutMs, _startCts.Token);
            RecordResult(result);
            return result;
        }
        finally
        {
            _startCts = null;
            _lifecycleGate.Release();
        }
    }

    internal async Task<object> NotifyExitAsync(string region, CancellationToken cancellationToken = default)
    {
        var state = ServerChanStore.Load();
        if (!ShouldSend(state, region, "exit", out string reason))
            return Skipped("exit", reason);
        string url = TryReadUrl(state, out string urlError);
        if (string.IsNullOrEmpty(url)) return Fail(url, "exit", urlError);

        try { _startCts?.Cancel(); } catch { }
        bool entered = await _lifecycleGate.WaitAsync(DefaultTimeoutMs, cancellationToken);
        if (!entered) return Fail(url, "exit", "等待启动推送超时");
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(DefaultTimeoutMs);
            var result = await SendAsync(url, "exit", region, 0, DefaultTimeoutMs, cts.Token);
            RecordResult(result);
            return result;
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    /// <summary>开箱推送：不占用启停锁，避免自动开箱阻塞启动/退出；直连 ServerChan 时只发稀有及以上。</summary>
    internal async Task<object> NotifyChestAsync(
        string region, string eventId, string place, long assetId,
        string assetName, string assetType, string rarity,
        CancellationToken cancellationToken = default)
    {
        var state = ServerChanStore.Load();
        if (!ShouldSend(state, region, "chest", out string reason))
            return Skipped("chest", reason);
        string url = TryReadUrl(state, out string urlError);
        if (string.IsNullOrEmpty(url)) return Fail(url, "chest", urlError);

        string normalized = NormalizeChestRarity(rarity);
        if (IsOfficialServerChan(url) && normalized is not ("rare" or "epic"))
            return Skipped("chest", "rarity_filter");

        string side = string.Equals(place, "right", StringComparison.OrdinalIgnoreCase) ? "右侧" : "左侧";
        string itemName = string.IsNullOrWhiteSpace(assetName) ? "#" + assetId : assetName.Trim();
        string label = normalized switch
        {
            "epic" => "史诗(金)",
            "rare" => "稀有(紫)",
            "uncommon" => "优良(蓝)",
            _ => "普通(灰)",
        };
        string title = normalized switch
        {
            "epic" => "WuwaTappoNative 开箱出金！",
            "rare" => "WuwaTappoNative 开箱出紫！",
            _ => "WuwaTappoNative 开箱获得物品",
        };
        string desp = side + "宝箱获得【" + label + "】" + itemName;
        var extra = new JsonObject
        {
            ["id"] = eventId ?? "",
            ["place"] = side == "右侧" ? "right" : "left",
            ["assetId"] = assetId,
            ["assetName"] = assetName ?? "",
            ["assetType"] = assetType ?? "",
            ["rarity"] = normalized,
        };
        var result = await SendAsync(url, "chest", region, 0, DefaultTimeoutMs, cancellationToken, extra, title, desp);
        RecordResult(result);
        return result;
    }

    /// <summary>启动/退出钩子用：阻塞调用线程，最多等待 timeoutMs；内部切到线程池避免 UI 上下文死锁。</summary>
    internal object NotifyExitBlocking(string region, int timeoutMs = DefaultTimeoutMs)
    {
        try
        {
            using var cts = new CancellationTokenSource(timeoutMs + 500);
            var task = Task.Run(() => NotifyExitAsync(region, cts.Token));
            if (!task.Wait(timeoutMs + 200))
                return new { ok = false, evt = "exit", error = "timeout" };
            return task.Result;
        }
        catch (Exception ex)
        {
            return new { ok = false, evt = "exit", error = ex.GetType().Name };
        }
    }

    /// <summary>
    /// 账号切换/退出时给旧账号发送 exit。旧账号此刻可能已经不算登录态，
    /// 因此这里绕过 AccountActive 门禁，只检查它自己的开关、地址与区服。
    /// </summary>
    internal object NotifyExitForAccount(string accountKey, string region, int timeoutMs = 1500)
    {
        var state = ServerChanStore.LoadFor(accountKey);
        if (!ShouldSend(state, region, "exit", out string reason, ignoreLogin: true))
            return Skipped("exit", reason);
        string url = TryReadUrl(state, out string urlError);
        if (string.IsNullOrEmpty(url)) return Fail(url, "exit", urlError);
        try
        {
            using var cts = new CancellationTokenSource(timeoutMs + 500);
            var task = SendAsync(url, "exit", region, 0, timeoutMs, cts.Token);
            if (!task.Wait(timeoutMs + 200)) return new { ok = false, evt = "exit", error = "timeout" };
            return task.Result;
        }
        catch (Exception ex)
        {
            return new { ok = false, evt = "exit", error = ex.GetType().Name };
        }
    }

    bool ShouldSend(ServerChanState state, string region, string evt, out string reason, bool ignoreLogin = false)
    {
        reason = "";
        // 未登录（含游客）时不自动推送；手动“发送测试”不走这里。
        if (!ignoreLogin && AccountActive != null && !AccountActive()) { reason = "not_logged_in"; return false; }
        if (state == null || !state.Enabled) { reason = "disabled"; return false; }
        bool enabledForEvent = evt switch
        {
            "start" => state.NotifyOnStart,
            "exit" => state.NotifyOnExit,
            "chest" => state.NotifyOnChest,
            _ => true,
        };
        if (!enabledForEvent) { reason = "switch_off"; return false; }
        if (string.IsNullOrEmpty(TryReadUrl(state, out _))) { reason = "no_url"; return false; }
        string scope = ServerChanStore.NormalizeScope(state.RegionScope);
        string current = NormalizeRegion(region);
        if (scope != "all" && scope != current) { reason = "region_scope"; return false; }
        return true;
    }

    async Task<object> SendAsync(
        string urlTemplate, string evt, string region, long tsOverride, int timeoutMs,
        CancellationToken cancellationToken, JsonObject extraFields = null,
        string titleOverride = null, string despOverride = null)
    {
        long started = Stopwatch.GetTimestamp();
        string title = titleOverride ?? evt switch
        {
            "start" => "WuwaTappoNative 已启动",
            "exit" => "WuwaTappoNative 已退出",
            _ => "WuwaTappoNative 推送测试",
        };
        string desp = despOverride ?? evt switch
        {
            "start" => "桌面端已启动（" + NormalizeRegion(region) + "），若配置了云挂机可自动让位。",
            "exit" => "桌面端已退出（" + NormalizeRegion(region) + "），云挂机可以恢复接管。",
            _ => "这是一条 ServerChan 推送测试。",
        };
        string action = evt switch { "start" => "offline", "exit" => "online", "chest" => "chest", _ => "ping" };
        long ts = tsOverride > 0 ? tsOverride : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        bool get = urlTemplate.Contains("{title}", StringComparison.Ordinal)
            || urlTemplate.Contains("{desp}", StringComparison.Ordinal);
        string url = ExpandTemplate(urlTemplate, evt, title, desp);
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri) || !IsHttp(uri))
            return Fail(url, evt, "Webhook 地址无效");

        try
        {
            using var request = new HttpRequestMessage(get ? HttpMethod.Get : HttpMethod.Post, uri);
            if (!get)
            {
                var payload = new JsonObject
                {
                    ["event"] = evt,
                    ["action"] = action,
                    ["source"] = "desktop",
                    ["client"] = ClientName,
                    ["region"] = NormalizeRegion(region),
                    ["ts"] = ts,
                    ["title"] = title,
                    ["desp"] = desp,
                };
                if (extraFields != null)
                {
                    foreach (var pair in extraFields)
                        payload[pair.Key] = pair.Value?.DeepClone();
                }
                request.Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
            }
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            linked.CancelAfter(timeoutMs);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, linked.Token)
                .ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync(linked.Token).ConfigureAwait(false);
            long elapsed = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            var parsed = ParseResponse(body);
            bool ok = (int)response.StatusCode is >= 200 and <= 299
                && (!parsed.HasCode || parsed.Code == 0)
                && parsed.Ok != false;
            string detail = parsed.Detail;
            if (string.IsNullOrEmpty(detail))
                detail = ok ? "HTTP " + (int)response.StatusCode : "HTTP " + (int)response.StatusCode;
            return new
            {
                ok,
                evt,
                eventName = evt,
                status = (int)response.StatusCode,
                detail = Trim(detail, 160),
                error = ok ? "" : "HTTP " + (int)response.StatusCode,
                elapsedMs = elapsed,
            };
        }
        catch (OperationCanceledException)
        {
            return Fail(url, evt, "timeout");
        }
        catch (Exception ex)
        {
            return Fail(url, evt, ex.GetType().Name);
        }
    }

    static (bool HasCode, long Code, bool? Ok, string Detail) ParseResponse(string body)
    {
        try
        {
            var node = JsonNode.Parse(body) as JsonObject;
            if (node == null) return (false, 0, null, "");
            bool hasCode = node["code"] is JsonValue codeValue;
            long code = hasCode ? ApiClient.ReadLong(node["code"]) : 0;
            bool? ok = null;
            if (node["ok"] is JsonValue okValue && okValue.TryGetValue<bool>(out bool okBool)) ok = okBool;
            string detail = ApiClient.ReadString(node["stateText"]);
            if (string.IsNullOrEmpty(detail)) detail = ApiClient.ReadString(node["message"]);
            return (hasCode, code, ok, detail);
        }
        catch
        {
            return (false, 0, null, "");
        }
    }

    void RecordResult(object result)
    {
        try
        {
            var node = JsonSerializer.SerializeToNode(result) as JsonObject;
            if (node == null) return;
            bool ok = node["ok"] is JsonValue v && v.TryGetValue<bool>(out bool b) && b;
            string evt = ApiClient.ReadString(node["evt"]);
            string detail = ApiClient.ReadString(node["detail"]);
            string error = ApiClient.ReadString(node["error"]);
            lock (_stateGate)
            {
                var state = ServerChanStore.Load();
                state.LastStatus = ok ? "success" : "failed";
                state.LastDetail = Trim(evt + (string.IsNullOrEmpty(detail) ? "" : ": " + detail), 160);
                state.LastError = ok ? "" : Trim(error, 160);
                state.LastAttemptMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if (ok) state.LastSuccessMs = state.LastAttemptMs;
                ServerChanStore.Save(state);
            }
        }
        catch { }
    }

    static object Skipped(string evt, string reason) => new
    {
        ok = false,
        evt,
        eventName = evt,
        skipped = true,
        error = reason,
        detail = reason,
    };

    static object Fail(string url, string evt, string error) => new
    {
        ok = false,
        evt,
        eventName = evt,
        error = error ?? "",
        detail = error ?? "",
    };

    internal static bool TryValidateTemplate(string template, out string error)
    {
        error = "";
        string text = (template ?? "").Trim();
        if (text.Length == 0) { error = "请填写 Webhook 地址"; return false; }
        if (text.Length > MaxUrlLength) { error = "Webhook 地址过长"; return false; }
        if (text.Any(char.IsControl)) { error = "Webhook 地址包含控制字符"; return false; }
        string probe = ExpandTemplate(text, "ping", "test", "test");
        if (!Uri.TryCreate(probe, UriKind.Absolute, out Uri uri) || !IsHttp(uri))
        {
            error = "Webhook 地址必须以 http:// 或 https:// 开头";
            return false;
        }
        if (string.IsNullOrWhiteSpace(uri.Host)) { error = "Webhook 地址缺少主机名"; return false; }
        return true;
    }

    internal static string MaskUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "";
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri)) return "已配置";
        string path = uri.AbsolutePath;
        int slash = path.LastIndexOf('/');
        string last = slash >= 0 ? path[(slash + 1)..] : path;
        string masked;
        if (last.Length == 0)
        {
            masked = path + "****";
        }
        else
        {
            int dot = last.LastIndexOf('.');
            masked = dot > 0 ? "****" + last[dot..] : "****";
            masked = (slash >= 0 ? path[..(slash + 1)] : "") + masked;
        }
        return uri.GetLeftPart(UriPartial.Authority) + masked;
    }

    static string ExpandTemplate(string template, string evt, string title, string desp)
    {
        return (template ?? "")
            .Replace("{event}", Uri.EscapeDataString(evt), StringComparison.Ordinal)
            .Replace("{title}", Uri.EscapeDataString(title), StringComparison.Ordinal)
            .Replace("{desp}", Uri.EscapeDataString(desp), StringComparison.Ordinal);
    }

    static bool IsHttp(Uri uri) =>
        uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
        || uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);

    internal static string NormalizeRegion(string region)
    {
        string value = (region ?? "").Trim().ToLowerInvariant();
        return value == "global" ? "global" : "cn";
    }

    static string NormalizeChestRarity(string rarity)
    {
        string value = (rarity ?? "").Trim().ToLowerInvariant();
        return value is "epic" or "rare" or "uncommon" or "common" ? value : "";
    }

    /// <summary>直连 ServerChan 官方时避免普通物品刷屏，只推送稀有/史诗。</summary>
    static bool IsOfficialServerChan(string urlTemplate)
    {
        string probe = ExpandTemplate(urlTemplate, "ping", "test", "test");
        if (!Uri.TryCreate(probe, UriKind.Absolute, out Uri uri)) return false;
        string host = uri.Host.ToLowerInvariant();
        return host == "sctapi.ftqq.com" || host == "sc.ftqq.com";
    }

    string CurrentRegion() => NormalizeRegion(SettingsSnapshotRegion());

    static string SettingsSnapshotRegion()
    {
        try { return ConfigStore.Load().ServerRegion; }
        catch { return "cn"; }
    }

    static string TryReadUrl(ServerChanState state, out string error)
    {
        error = "";
        if (state == null || string.IsNullOrEmpty(state.UrlProtected)) return "";
        try { return Dpapi.Unprotect(state.UrlProtected).Trim(); }
        catch
        {
            error = "Webhook 地址解密失败，请重新配置";
            return "";
        }
    }

    static string Trim(string value, int max)
    {
        string text = (value ?? "").Trim();
        return text.Length > max ? text[..max] : text;
    }

    public void Dispose()
    {
        try { _startCts?.Cancel(); } catch { }
        _lifecycleGate.Dispose();
        _http.Dispose();
    }
}
