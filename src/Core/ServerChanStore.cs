using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WuwatappoNative.Core;

/// <summary>ServerChan/Webhook 推送配置。URL 可能含私人密钥，只以 DPAPI 密文落盘。</summary>
internal sealed class ServerChanState
{
    [JsonPropertyName("schema")] public int Schema { get; set; } = 1;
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

/// <summary>serverchan.json 的原子读写；和 config.json/theme_presets.json 一样独立存放。</summary>
internal static class ServerChanStore
{
    static readonly object Gate = new();

    internal static ServerChanState Load()
    {
        lock (Gate)
        {
            try
            {
                if (!File.Exists(Paths.ServerChanFile)) return new ServerChanState();
                var state = JsonSerializer.Deserialize<ServerChanState>(
                    File.ReadAllText(Paths.ServerChanFile),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                return Normalize(state);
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
                state = Normalize(state);
                Directory.CreateDirectory(Paths.Root);
                string tmp = Paths.ServerChanFile + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(tmp, Paths.ServerChanFile, true);
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("ServerChan 配置写入失败：" + ex.GetType().Name, "serverchan");
                return false;
            }
        }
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
