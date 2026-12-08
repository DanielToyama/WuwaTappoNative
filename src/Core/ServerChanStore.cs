using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WuwatappoNative.Core;

/// <summary>ServerChan/Webhook 推送配置。URL 可能含私人密钥，只以 DPAPI 密文落盘。</summary>
internal sealed class ServerChanState
{    [JsonPropertyName("schema")] public int Schema { get; set; } = 1;
    [JsonPropertyName("enabled")] public bool Enabled { get; set; }
    [JsonPropertyName("notifyOnStart")] public bool NotifyOnStart { get; set; } = true;
    [JsonPropertyName("notifyOnExit")] public bool NotifyOnExit { get; set; } = true;
    [JsonPropertyName("notifyOnChest")] public bool NotifyOnChest { get; set; } = true;
    [JsonPropertyName("regionScope")] public string RegionScope { get; set; } = "all";
    [JsonPropertyName("urlProtected")] public string UrlProtected { get; set; } = "";
    [JsonPropertyName("lastStatus")] public string LastStatus { get; set; } = "";
    [JsonPropertyName("lastDetail")] public string LastDetail { get; set; } = "";
    [JsonPropertyName("lastError")] public string LastError { get; set; } = "";
    [JsonPropertyName("lastAttemptMs")] public long LastAttemptMs { get; set; }
    [JsonPropertyName("lastSuccessMs")] public long LastSuccessMs { get; set; }

    public ServerChanState Clone() => new()
    {
        Schema = Schema,
        Enabled = Enabled,
        NotifyOnStart = NotifyOnStart,
        NotifyOnExit = NotifyOnExit,
        NotifyOnChest = NotifyOnChest,
        RegionScope = RegionScope,
        UrlProtected = UrlProtected,
        LastStatus = LastStatus,
        LastDetail = LastDetail,
        LastError = LastError,
        LastAttemptMs = LastAttemptMs,
        LastSuccessMs = LastSuccessMs,
    };
}

/// <summary>serverchan.json v2：按账号身份保存各自的 Webhook 配置。</summary>
internal sealed class ServerChanFileState
{
    [JsonPropertyName("schema")] public int Schema { get; set; } = 2;
    [JsonPropertyName("accounts")] public Dictionary<string, ServerChanState> Accounts { get; set; }
        = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>serverchan.json 的原子读写；和 config.json/theme_presets.json 一样独立存放。</summary>
internal static class ServerChanStore
{
    static readonly object Gate = new();
    static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    static string _accountKey = "default";

    /// <summary>当前账号键（region:cuid）；ServerChanService 的所有读写都跟随它。</summary>
    internal static string CurrentAccountKey => _accountKey;

    internal static string KeyFor(string region, string cuid)
    {
        string id = (cuid ?? "").Trim();
        if (id.Length == 0) return "default";
        string r = string.Equals((region ?? "").Trim(), "global", StringComparison.OrdinalIgnoreCase)
            ? "global" : "cn";
        return r + ":" + id;
    }

    /// <summary>切换账号时把后续读写指向该账号；首次迁移旧版单账号配置时会复制给第一个真实账号。</summary>
    internal static void SetAccountKey(string accountKey)
    {
        lock (Gate)
        {
            string next = string.IsNullOrWhiteSpace(accountKey) ? "default" : accountKey.Trim();
            if (string.Equals(next, _accountKey, StringComparison.OrdinalIgnoreCase)) return;
            if (next != "default")
            {
                try
                {
                    var file = ReadFileUnlocked();
                    if (!file.Accounts.ContainsKey(next)
                        && file.Accounts.TryGetValue("default", out var legacy)
                        && !string.IsNullOrEmpty(legacy?.UrlProtected))
                    {
                        file.Accounts[next] = legacy.Clone();
                        WriteFileUnlocked(file);
                    }
                }
                catch { }
            }
            _accountKey = next;
        }
    }

    internal static ServerChanState Load() => LoadFor(_accountKey);

    internal static ServerChanState LoadFor(string accountKey)
    {
        lock (Gate)
        {
            try
            {
                var file = ReadFileUnlocked();
                string key = string.IsNullOrWhiteSpace(accountKey) ? _accountKey : accountKey.Trim();
                if (file.Accounts.TryGetValue(key, out var state)) return Normalize(state);
                return new ServerChanState();
            }
            catch (Exception ex)
            {
                Log.Warn("ServerChan 配置读取失败：" + ex.GetType().Name, "serverchan");
                return new ServerChanState();
            }
        }
    }

    internal static bool Save(ServerChanState state)
    {
        if (state == null) return false;
        lock (Gate)
        {
            try
            {
                var file = ReadFileUnlocked();
                file.Accounts[_accountKey] = Normalize(state);
                return WriteFileUnlocked(file);
            }
            catch (Exception ex)
            {
                Log.Warn("ServerChan 配置写入失败：" + ex.GetType().Name, "serverchan");
                return false;
            }
        }
    }

    static ServerChanFileState ReadFileUnlocked()
    {
        if (!File.Exists(Paths.ServerChanFile)) return new ServerChanFileState();
        string json = File.ReadAllText(Paths.ServerChanFile);
        using (var doc = JsonDocument.Parse(json))
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return new ServerChanFileState();
            if (doc.RootElement.TryGetProperty("accounts", out _))
                return JsonSerializer.Deserialize<ServerChanFileState>(json, JsonOptions)
                    ?? new ServerChanFileState();
        }
        // v1 单账号文件：迁移到当前账号，保留原有 URL 与开关。
        var legacy = JsonSerializer.Deserialize<ServerChanState>(json, JsonOptions);
        var migrated = new ServerChanFileState();
        migrated.Accounts[_accountKey] = Normalize(legacy);
        WriteFileUnlocked(migrated);
        return migrated;
    }

    static bool WriteFileUnlocked(ServerChanFileState file)
    {
        file ??= new ServerChanFileState();
        file.Schema = 2;
        Directory.CreateDirectory(Paths.Root);
        string tmp = Paths.ServerChanFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(file, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, Paths.ServerChanFile, true);
        return true;
    }

    internal static ServerChanState Normalize(ServerChanState state)
    {
        state ??= new ServerChanState();
        state.Schema = 1;
        state.RegionScope = NormalizeScope(state.RegionScope);
        state.UrlProtected = (state.UrlProtected ?? "").Trim();
        state.LastStatus = Trim(state.LastStatus, 32);
        state.LastDetail = Trim(state.LastDetail, 160);
        state.LastError = Trim(state.LastError, 160);
        state.LastAttemptMs = Math.Max(0, state.LastAttemptMs);
        state.LastSuccessMs = Math.Max(0, state.LastSuccessMs);
        return state;
    }

    internal static string NormalizeScope(string scope)
    {
        string value = (scope ?? "").Trim().ToLowerInvariant();
        return value is "cn" or "global" ? value : "all";
    }

    static string Trim(string value, int max)
    {
        string text = (value ?? "").Trim();
        return text.Length > max ? text[..max] : text;
    }
}
