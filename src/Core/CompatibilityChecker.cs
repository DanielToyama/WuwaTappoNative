using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace WuwatappoNative.Core;

/// <summary>
/// 按版本的强制停机规则。静态 compatibility.json 不再有全局开关：
/// 命中规则的版本停止联网并提示必须更新，未命中的版本（包括只有新版本可用的情况）完全不受影响。
/// </summary>
public sealed class CompatibilityOfflineRule
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    /// <summary>版本 ≥ from 时适用（可选）。</summary>
    [JsonPropertyName("from")] public string From { get; set; } = "";
    /// <summary>版本 ≤ to 时适用（可选）。</summary>
    [JsonPropertyName("to")] public string To { get; set; } = "";
    /// <summary>版本 &lt; below 时适用（可选）。</summary>
    [JsonPropertyName("below")] public string Below { get; set; } = "";
    /// <summary>更新到此版本即可恢复联网；弹窗里会提示。</summary>
    [JsonPropertyName("updateTo")] public string UpdateTo { get; set; } = "";
    [JsonPropertyName("reason")] public string Reason { get; set; } = "";
    [JsonPropertyName("reasonEn")] public string ReasonEn { get; set; } = "";
    [JsonPropertyName("reasonJa")] public string ReasonJa { get; set; } = "";
}

/// <summary>项目维护者发布的兼容性状态。客户端只读取静态 JSON，不上传任何数据。</summary>
public sealed class CompatibilityInfo
{
    [JsonPropertyName("schema")] public int Schema { get; set; } = 1;
    [JsonPropertyName("updatedAt")] public string UpdatedAt { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "unknown";
    [JsonPropertyName("message")] public string Message { get; set; } = "";
    [JsonPropertyName("messageEn")] public string MessageEn { get; set; } = "";
    [JsonPropertyName("messageJa")] public string MessageJa { get; set; } = "";
    [JsonPropertyName("native")] public CompatibilityNative Native { get; set; } = new();
    [JsonPropertyName("official")] public CompatibilityOfficial Official { get; set; } = new();
    [JsonPropertyName("protocol")] public CompatibilityProtocol Protocol { get; set; } = new();
    /// <summary>按版本的强制停机规则，按顺序首个命中生效。</summary>
    [JsonPropertyName("offlineRules")] public List<CompatibilityOfflineRule> OfflineRules { get; set; } = new();
    /// <summary>由客户端直接读取官方清单后生成的判断，不来自 compatibility.json。</summary>
    [JsonPropertyName("officialCheck")] public OfficialCheckStatus OfficialCheck { get; set; }

    /// <summary>由 CompatibilityGate.Evaluate 填写：当前版本命中的规则；未命中为 null。</summary>
    [JsonPropertyName("offlineRule")] public CompatibilityOfflineRule OfflineRule { get; set; }
    /// <summary>当前版本被要求更新（命中 offlineRules）。“只是有新版本可用”不会置位。</summary>
    [JsonPropertyName("updateRequired")] public bool UpdateRequired { get; set; }
    /// <summary>要求更新到的版本：命中规则的 updateTo，缺失时回退 native.latest。</summary>
    [JsonPropertyName("updateTo")] public string UpdateTo { get; set; } = "";

    [JsonIgnore] public string SourceUrl { get; set; } = "";
    [JsonIgnore] public bool IsUnsafe => string.Equals(Status, "unsafe", StringComparison.OrdinalIgnoreCase)
        || string.Equals(Status, "maintenance", StringComparison.OrdinalIgnoreCase);
}

public sealed class CompatibilityNative
{
    /// <summary>最新发布版本；每次发版更新。</summary>
    [JsonPropertyName("latest")] public string Latest { get; set; } = "";
    /// <summary>仍兼容当前官方协议的最低版本；只在兼容基线变化时提升，不随普通修复版更新。</summary>
    [JsonPropertyName("minSafe")] public string MinSafe { get; set; } = "";
}

public sealed class CompatibilityOfficial
{
    [JsonPropertyName("cn")] public CompatibilityRegion Cn { get; set; } = new();
    [JsonPropertyName("global")] public CompatibilityRegion Global { get; set; } = new();
}

public sealed class CompatibilityRegion
{
    [JsonPropertyName("latest")] public string Latest { get; set; } = "";
    [JsonPropertyName("minOta")] public string MinOta { get; set; } = "";
    /// <summary>没有单独维护该区服清单时，是否沿用国服的判断。</summary>
    [JsonPropertyName("inheritCn")] public bool InheritCn { get; set; }
}

public sealed class CompatibilityProtocol
{
    [JsonPropertyName("testedOfficial")] public string TestedOfficial { get; set; } = "";
    [JsonPropertyName("generation")] public int Generation { get; set; }
    [JsonPropertyName("breaking")] public bool Breaking { get; set; }
}

/// <summary>
/// 统一联网门禁：命中的 offlineRules、status=unsafe/maintenance 永远拒绝；官方强制更新默认拒绝，
/// 但允许用户对当前官方版本显式确认“自担风险继续联网”。
/// UI 与原生层使用同一套判断，避免“横幅显示不安全但操作仍然成功”。
/// </summary>
public static class CompatibilityGate
{
    /// <summary>
    /// 按顺序返回第一条命中 version 的规则。规则至少要有一个界（from / to / below），
    /// 某个界解析失败时整条规则忽略，避免配置错误误伤所有用户。
    /// 版本比较与更新检查一致：同一基线的正式版高于测试版。
    /// </summary>
    public static CompatibilityOfflineRule Match(IEnumerable<CompatibilityOfflineRule> rules, string version)
    {
        if (rules == null || !UpdateVersion.TryParse(version, out var current)) return null;
        foreach (var rule in rules)
        {
            if (rule != null && Matches(rule, current)) return rule;
        }
        return null;
    }

    static bool Matches(CompatibilityOfflineRule rule, UpdateVersion current)
    {
        bool bounded = false;
        if (!string.IsNullOrWhiteSpace(rule.From))
        {
            if (!UpdateVersion.TryParse(rule.From, out var from) || current.CompareTo(from) < 0) return false;
            bounded = true;
        }
        if (!string.IsNullOrWhiteSpace(rule.To))
        {
            if (!UpdateVersion.TryParse(rule.To, out var to) || current.CompareTo(to) > 0) return false;
            bounded = true;
        }
        if (!string.IsNullOrWhiteSpace(rule.Below))
        {
            if (!UpdateVersion.TryParse(rule.Below, out var below) || current.CompareTo(below) >= 0) return false;
            bounded = true;
        }
        return bounded;
    }

    public static CompatibilityOfflineRule MatchedRule(CompatibilityInfo info, string version = null)
        => Match(info?.OfflineRules, version ?? AppUserAgent.Version);

    /// <summary>把当前版本的规则判定写回 info，供面板 / 桌宠使用。每次刷新兼容状态后调用。</summary>
    public static void Evaluate(CompatibilityInfo info, string version = null)
    {
        if (info == null) return;
        info.OfflineRule = MatchedRule(info, version);
        info.UpdateRequired = info.OfflineRule != null;
        string target = (info.OfflineRule?.UpdateTo ?? "").Trim();
        info.UpdateTo = target.Length > 0 ? target : (info.Native?.Latest ?? "").Trim();
    }

    public static string BlockedReason(CompatibilityInfo info, Settings cfg = null, string version = null)
    {
        if (info == null) return "";
        string current = version ?? AppUserAgent.Version;
        var rule = MatchedRule(info, current);
        if (rule != null)
        {
            string reason = LocalizedReason(rule.Reason, rule.ReasonEn, rule.ReasonJa);
            string target = (rule.UpdateTo ?? "").Trim();
            string text = target.Length > 0
                ? $"当前版本 {current} 已停止联网，请更新到 {target} 或更高版本。"
                : $"当前版本 {current} 已停止联网，请更新后再使用。";
            return reason.Length == 0 ? text : text + " " + reason;
        }
        string status = (info.Status ?? "").Trim().ToLowerInvariant();
        if (status == "unsafe")
            return "当前版本状态为不安全，已暂停联网操作。" + Detail(info.Message);
        if (status == "maintenance")
            return "官方服务维护中，已暂停联网操作。" + Detail(info.Message);
        if (string.Equals(info.OfficialCheck?.State, "forced", StringComparison.OrdinalIgnoreCase))
        {
            string officialVersion = (info.OfficialCheck?.OfficialVersion ?? "").Trim();
            bool accepted = cfg != null
                && officialVersion.Length > 0
                && string.Equals((cfg.ForcedOnlineAcceptedVersion ?? "").Trim(), officialVersion, StringComparison.OrdinalIgnoreCase);
            if (!accepted)
                return "官方客户端已强制更新，当前 Native 尚未验证，已暂停联网操作。" + Detail(info.OfficialCheck?.Message);
        }
        return "";
    }

    public static bool IsBlocked(CompatibilityInfo info, Settings cfg, out string reason)
    {
        reason = BlockedReason(info, cfg);
        return !string.IsNullOrEmpty(reason);
    }

    public static bool IsBlocked(CompatibilityInfo info, out string reason) => IsBlocked(info, null, out reason);

    /// <summary>按界面语言选取维护者提供的原因；缺少译文时回退中文。</summary>
    public static string LocalizedReason(string zh, string en, string ja)
    {
        string pick = Localization.Current switch { "en" => en, "ja" => ja, _ => zh };
        string text = (pick ?? "").Trim();
        return text.Length > 0 ? text : (zh ?? "").Trim();
    }

    static string Detail(string message)
    {
        message = (message ?? "").Trim();
        return message.Length == 0 ? "" : " " + message;
    }
}

/// <summary>读取远端 compatibility.json；失败时返回上次成功结果或不阻塞。</summary>
public static class CompatibilityChecker
{
    public const string PageUrl = "https://code.danieluu.top/WuwaTappoNative/";

    /// <summary>
    /// 兼容性状态地址。默认读取线上 JSON；测试环境可用启动参数 --compat-url=&lt;http(s) 地址&gt; 指向本地
    /// （如 tools/compat-preview-server.mjs），不改线上配置也能验证“必须更新”形态。
    /// </summary>
    public static readonly string JsonUrl = ResolveJsonUrl();
    /// <summary>测试模式（--compat-url 生效）：缩短缓存与刷新间隔，便于在运行中观察“进入 / 解除必须更新”。</summary>
    public static readonly bool UsesOverrideUrl = ReadCompatUrlOverride().Length > 0;

    static readonly HttpClient Http = CreateClient();
    static readonly object Gate = new();
    static CompatibilityInfo _cached;
    static DateTimeOffset _cachedUntil = DateTimeOffset.MinValue;

    static string ResolveJsonUrl()
    {
        string overrideUrl = ReadCompatUrlOverride();
        if (overrideUrl.Length > 0)
        {
            Log.Write("兼容性状态地址已由启动参数覆盖（仅测试用）：" + overrideUrl);
            return overrideUrl;
        }
        return PageUrl + "compatibility.json";
    }

    /// <summary>读取 --compat-url=地址 或 --compat-url 地址；只接受 http / https 绝对地址，否则忽略。</summary>
    static string ReadCompatUrlOverride()
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i] ?? "";
                string value;
                if (arg.StartsWith("--compat-url=", StringComparison.OrdinalIgnoreCase))
                    value = arg.Substring("--compat-url=".Length);
                else if (string.Equals(arg, "--compat-url", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    value = args[++i];
                else continue;
                value = (value ?? "").Trim();
                if (value.Length == 0) continue;
                return Uri.TryCreate(value, UriKind.Absolute, out var uri)
                       && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                    ? value
                    : "";
            }
        }
        catch { }
        return "";
    }

    static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        // 带完整显示版本（含 beta 后缀）：服务端 Worker 用它判断是否需要替旧版客户端代为判定停机规则。
        client.DefaultRequestHeaders.UserAgent.ParseAdd("WuwatappoNative/" + AppUserAgent.Version);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return client;
    }

    public static async Task<CompatibilityInfo> CheckAsync(bool force = false)
    {
        lock (Gate)
        {
            if (!force && _cached != null && DateTimeOffset.UtcNow < _cachedUntil) return _cached;
        }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, JsonUrl + "?v=" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            req.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
            using var resp = await Http.SendAsync(req).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            string json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            var info = JsonSerializer.Deserialize<CompatibilityInfo>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
            });
            if (info == null || info.Schema != 1)
                throw new InvalidOperationException("兼容性状态 JSON 版本不支持");
            info.SourceUrl = JsonUrl;
            lock (Gate)
            {
                _cached = info;
                _cachedUntil = DateTimeOffset.UtcNow.Add(CacheLifetime);
            }
            return info;
        }
        catch (Exception ex)
        {
            Log.Write("读取版本状态失败：" + ex.Message);
            lock (Gate) _cachedUntil = DateTimeOffset.UtcNow.Add(UsesOverrideUrl ? TimeSpan.FromSeconds(10) : TimeSpan.FromMinutes(10));
            lock (Gate) return _cached;
        }
    }

    static TimeSpan CacheLifetime => UsesOverrideUrl ? TimeSpan.FromSeconds(10) : TimeSpan.FromMinutes(30);
}
