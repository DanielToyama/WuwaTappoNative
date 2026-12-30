using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WuwatappoNative.Core;

/// <summary>官方 1.0.7 登录/设备接口使用的本机设备身份。不包含硬件标识或账号凭据。</summary>
public sealed class LoginDeviceIdentity
{
    public string DeviceId { get; init; } = "";
    public string DeviceName { get; init; } = "";
    public string Platform { get; init; } = "windows";
}

internal sealed class LoginDeviceRecord
{
    [JsonPropertyName("schema")] public int Schema { get; set; } = 1;
    [JsonPropertyName("device_id")] public string DeviceId { get; set; } = "";
    [JsonPropertyName("device_name")] public string DeviceName { get; set; } = "";
    [JsonPropertyName("platform")] public string Platform { get; set; } = "windows";
}

/// <summary>
/// 本机设备标识持久化：首次启动生成 32 位十六进制 device_id 后固定复用，
/// 独立于账号 token 和 config.json，读写失败时回退为可用的内存值。
/// </summary>
public static class LoginDeviceStore
{
    public const int MaxFieldCodePoints = 32;
    public const string DefaultDeviceName = "Windows PC";
    const int SchemaVersion = 1;

    static readonly object Gate = new();
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    static LoginDeviceIdentity _cached;
    static string _cachedPath;

    internal static void ResetForTests()
    {
        lock (Gate)
        {
            _cached = null;
            _cachedPath = null;
        }
    }

    public static LoginDeviceIdentity LoadOrCreate()
    {
        lock (Gate)
        {
            string path = Paths.LoginDeviceFile;
            if (_cached != null && string.Equals(_cachedPath, path, StringComparison.OrdinalIgnoreCase))
                return _cached;

            LoginDeviceRecord record = null;
            try
            {
                if (File.Exists(path))
                    record = JsonSerializer.Deserialize<LoginDeviceRecord>(File.ReadAllText(path), Options);
            }
            catch (Exception ex)
            {
                Log.Warn("设备标识读取失败，将重新生成：" + ex.GetType().Name, "device");
            }

            string id = TruncateField(record?.DeviceId);
            string name = TruncateField(record?.DeviceName);
            string platform = TruncateField(record?.Platform);
            bool changed = record == null || record.Schema != SchemaVersion
                || !string.Equals(id, record.DeviceId, StringComparison.Ordinal)
                || !string.Equals(name, record.DeviceName, StringComparison.Ordinal)
                || !string.Equals(platform, record.Platform, StringComparison.Ordinal);

            if (string.IsNullOrEmpty(id))
            {
                id = Guid.NewGuid().ToString("N");
                changed = true;
            }
            if (string.IsNullOrEmpty(name))
            {
                name = DefaultDeviceName;
                changed = true;
            }
            if (string.IsNullOrEmpty(platform))
            {
                platform = "windows";
                changed = true;
            }
            if (!string.Equals(platform, "windows", StringComparison.Ordinal))
            {
                platform = "windows";
                changed = true;
            }

            var identity = new LoginDeviceIdentity { DeviceId = id, DeviceName = name, Platform = platform };
            if (changed) Save(path, identity);
            _cached = identity;
            _cachedPath = path;
            return identity;
        }
    }

    /// <summary>按官方规则 trim 后最多保留 32 个 Unicode 码点（代理对算一个字符）。</summary>
    internal static string TruncateField(string value)
    {
        string trimmed = (value ?? "").Trim();
        if (trimmed.Length == 0) return "";
        var sb = new StringBuilder();
        int count = 0;
        foreach (var rune in trimmed.EnumerateRunes())
        {
            if (count >= MaxFieldCodePoints) break;
            sb.Append(rune.ToString());
            count++;
        }
        return sb.ToString();
    }

    internal static string LocalDeviceName()
    {
        string raw = "";
        try { raw = Environment.MachineName; } catch { }
        string name = TruncateField(raw);
        return string.IsNullOrEmpty(name) ? DefaultDeviceName : name;
    }

    static void Save(string path, LoginDeviceIdentity identity)
    {
        try
        {
            Directory.CreateDirectory(Paths.Root);
            var record = new LoginDeviceRecord
            {
                Schema = SchemaVersion,
                DeviceId = identity.DeviceId,
                DeviceName = identity.DeviceName,
                Platform = identity.Platform,
            };
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(record, Options), new UTF8Encoding(false));
            File.Move(tmp, path, true);
        }
        catch (Exception ex)
        {
            Log.Warn("设备标识写入失败：" + ex.GetType().Name, "device");
        }
    }
}
