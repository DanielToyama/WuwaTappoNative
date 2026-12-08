using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WuwatappoNative.Core;

/// <summary>一个已保存的登录态；token 只以 DPAPI 密文落盘，不进入 config.json。</summary>
internal sealed class AccountSession
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("region")] public string Region { get; set; } = "cn";
    [JsonPropertyName("cuid")] public string Cuid { get; set; } = "";
    [JsonPropertyName("userId")] public long UserId { get; set; }
    [JsonPropertyName("playerId")] public long PlayerId { get; set; }
    [JsonPropertyName("roleId")] public long RoleId { get; set; }
    [JsonPropertyName("nickname")] public string Nickname { get; set; } = "";
    [JsonPropertyName("characterAssetId")] public long CharacterAssetId { get; set; }
    [JsonPropertyName("accessoryAssetId")] public long AccessoryAssetId { get; set; }
    [JsonPropertyName("cloudCharacterAssetId")] public long CloudCharacterAssetId { get; set; }
    [JsonPropertyName("cloudAccessoryAssetId")] public long CloudAccessoryAssetId { get; set; }
    [JsonPropertyName("localAppearance")] public bool LocalAppearance { get; set; }
    [JsonPropertyName("tokenExpireMs")] public long TokenExpireMs { get; set; }
    [JsonPropertyName("tokenProtected")] public string TokenProtected { get; set; } = "";
    [JsonPropertyName("savedAtMs")] public long SavedAtMs { get; set; }
    [JsonPropertyName("lastUsedMs")] public long LastUsedMs { get; set; }
}

internal sealed class AccountSessionFile
{
    [JsonPropertyName("schema")] public int Schema { get; set; } = 1;
    [JsonPropertyName("sessions")] public List<AccountSession> Sessions { get; set; } = new();
}

/// <summary>
/// 多账号切换的本地登录态列表。只保存切换所需的最小字段；
/// 任何读写/解密失败都当作该登录态不可用，不影响当前账号。
/// </summary>
internal static class AccountSessionStore
{
    const int MaxSessions = 20;
    static readonly object Gate = new();
    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    internal static string SessionId(string region, string cuid) => ServerChanStore.KeyFor(region, cuid);

    internal static AccountSessionFile Load()
    {
        lock (Gate)
        {
            try
            {
                if (!File.Exists(Paths.AccountsFile)) return new AccountSessionFile();
                var file = JsonSerializer.Deserialize<AccountSessionFile>(
                    File.ReadAllText(Paths.AccountsFile), Options) ?? new AccountSessionFile();
                file.Sessions = (file.Sessions ?? new List<AccountSession>())
                    .Where(s => s != null && !string.IsNullOrWhiteSpace(s.Id) && !string.IsNullOrWhiteSpace(s.TokenProtected))
                    .GroupBy(s => s.Id, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.OrderByDescending(s => s.LastUsedMs).First())
                    .OrderByDescending(s => s.LastUsedMs)
                    .Take(MaxSessions)
                    .ToList();
                return file;
            }
            catch (Exception ex)
            {
                Log.Warn("账号切换列表读取失败：" + ex.GetType().Name, "account");
                return new AccountSessionFile();
            }
        }
    }

    internal static bool SaveCurrent(Settings cfg, bool touchLastUsed = true)
    {
        if (cfg == null || string.IsNullOrWhiteSpace(cfg.Token) || string.IsNullOrWhiteSpace(cfg.Cuid))
            return false;
        string id = SessionId(cfg.ServerRegion, cfg.Cuid);
        if (id == "default") return false;
        lock (Gate)
        {
            try
            {
                var file = Load();
                var session = file.Sessions.FirstOrDefault(s =>
                    string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
                if (session == null)
                {
                    session = new AccountSession { Id = id, SavedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
                    file.Sessions.Add(session);
                }
                session.Region = string.Equals(cfg.ServerRegion, "global", StringComparison.OrdinalIgnoreCase)
                    ? "global" : "cn";
                session.Cuid = cfg.Cuid;
                session.UserId = cfg.UserId;
                session.PlayerId = cfg.PlayerId;
                session.RoleId = cfg.RoleId;
                session.Nickname = cfg.Nickname ?? "";
                session.CharacterAssetId = cfg.CharacterAssetId;
                session.AccessoryAssetId = cfg.AccessoryAssetId;
                session.CloudCharacterAssetId = cfg.CloudCharacterAssetId;
                session.CloudAccessoryAssetId = cfg.CloudAccessoryAssetId;
                session.LocalAppearance = cfg.LocalAppearance;
                session.TokenExpireMs = cfg.TokenExpireMs;
                session.TokenProtected = Dpapi.Protect(cfg.Token);
                if (touchLastUsed) session.LastUsedMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                file.Schema = 1;
                file.Sessions = file.Sessions
                    .OrderByDescending(s => s.LastUsedMs)
                    .Take(MaxSessions)
                    .ToList();
                Directory.CreateDirectory(Paths.Root);
                string tmp = Paths.AccountsFile + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(file, Options));
                File.Move(tmp, Paths.AccountsFile, true);
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("账号切换列表写入失败：" + ex.GetType().Name, "account");
                return false;
            }
        }
    }

    internal static bool TryGet(string id, out AccountSession session)
    {
        session = null;
        if (string.IsNullOrWhiteSpace(id)) return false;
        var file = Load();
        session = file.Sessions.FirstOrDefault(s =>
            string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
        return session != null;
    }

    internal static string UnprotectToken(AccountSession session)
        => session == null ? "" : Dpapi.Unprotect(session.TokenProtected);

    /// <summary>
    /// 找出登录态已被后续登录覆盖的账号：两个不同 Cuid 的会话保存了同一个 token。
    /// 这通常发生在旧版登录中间态把新 token 写进旧账号；保留最可信的一条，其余标记失效。
    /// </summary>
    internal static HashSet<string> FindStaleSessionIds(string currentId = "")
    {
        var stale = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var file = Load();
            var groups = new Dictionary<string, List<AccountSession>>(StringComparer.Ordinal);
            foreach (var session in file.Sessions)
            {
                string token;
                try { token = Dpapi.Unprotect(session.TokenProtected); }
                catch { continue; }
                if (string.IsNullOrEmpty(token)) continue;
                if (!groups.TryGetValue(token, out var list))
                    groups[token] = list = new List<AccountSession>();
                list.Add(session);
            }
            foreach (var group in groups.Values)
            {
                if (group.Select(s => s.Cuid).Distinct(StringComparer.OrdinalIgnoreCase).Count() <= 1)
                    continue;
                var owner = group.FirstOrDefault(s =>
                        string.Equals(s.Id, currentId, StringComparison.OrdinalIgnoreCase))
                    ?? group.OrderByDescending(s => s.SavedAtMs).First();
                foreach (var session in group)
                    if (!ReferenceEquals(session, owner)) stale.Add(session.Id);
            }
        }
        catch { }
        return stale;
    }
}
