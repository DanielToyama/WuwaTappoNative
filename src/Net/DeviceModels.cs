using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace WuwatappoNative.Net;

public sealed class DeviceRow
{
    public string DeviceId { get; init; } = "";
    public string DeviceName { get; init; } = "";
    public string Platform { get; init; } = "";
    public long? LastActiveAt { get; init; }
}

/// <summary>
/// 官方 1.0.7 设备列表结构（12001 错误 data / GET user/devices data）。
/// 字段解析严格按官方前端规则：无效行跳过，计数/上限非法回退，字段类型不对按缺省处理。
/// </summary>
public sealed class DeviceLimitPayload
{
    public List<DeviceRow> Devices { get; } = new();
    public int Count { get; set; }
    public int? Limit { get; set; }
    public string ActiveDeviceId { get; set; } = "";
    public string PendingDeviceId { get; set; } = "";
    public string KickTicket { get; set; } = "";
    public long? KickExpireAt { get; set; }

    public bool HasKickTicket => !string.IsNullOrEmpty(KickTicket);

    public static DeviceLimitPayload Parse(JsonNode raw)
    {
        if (raw is not JsonObject obj) return null;
        if (obj["devices"] is not JsonArray arr) return null;

        var payload = new DeviceLimitPayload();
        foreach (var item in arr)
        {
            if (item is not JsonObject row) continue;
            string id = (ReadStringExact(row["device_id"]) ?? "").Trim();
            if (id.Length == 0) continue;
            string name = (ReadStringExact(row["device_name"]) ?? "").Trim();
            string platform = (ReadStringExact(row["platform"]) ?? "").Trim();
            long? lastActive = null;
            if (DeviceSessionRules.TryReadSafeInteger(row["last_active_at"], out long ts) && ts > 0 && ts <= DeviceSessionRules.MaxTimestampMs)
                lastActive = ts;
            payload.Devices.Add(new DeviceRow
            {
                DeviceId = id,
                DeviceName = name,
                Platform = platform,
                LastActiveAt = lastActive,
            });
        }
        // 官方 parseLoginDeviceLimit：没有任何有效设备时整组视为无效（空数组同样无效）。
        if (payload.Devices.Count == 0) return null;

        payload.Count = payload.Devices.Count;
        if (DeviceSessionRules.TryReadSafeInteger(obj["count"], out long count) && count >= 0 && count <= int.MaxValue)
            payload.Count = (int)count;

        if (DeviceSessionRules.TryReadSafeInteger(obj["limit"], out long limit) && limit > 0 && limit <= int.MaxValue)
            payload.Limit = (int)limit;

        payload.ActiveDeviceId = (ReadStringExact(obj["active_device_id"]) ?? "").Trim();
        payload.PendingDeviceId = (ReadStringExact(obj["pending_device_id"]) ?? "").Trim();
        payload.KickTicket = (ReadStringExact(obj["kick_ticket"]) ?? "").Trim();
        if (DeviceSessionRules.TryReadSafeInteger(obj["kick_expire_at"], out long expire)
            && expire > 0 && expire <= DeviceSessionRules.MaxTimestampMs)
            payload.KickExpireAt = expire;

        return payload;
    }

    public object ToUiPayload(string localDeviceId = null)
    {
        return new
        {
            devices = Devices.Select(d => new
            {
                deviceId = d.DeviceId,
                name = string.IsNullOrWhiteSpace(d.DeviceName) ? "UNKNOW" : d.DeviceName,
                platform = d.Platform,
                lastActiveAt = d.LastActiveAt,
            }).ToList(),
            count = Count,
            limit = Limit,
            activeDeviceId = ActiveDeviceId,
            pendingDeviceId = PendingDeviceId,
            localDeviceId = localDeviceId ?? "",
        };
    }

    internal static string ReadStringExact(JsonNode node)
    {
        try
        {
            if (node is JsonValue value && value.TryGetValue<string>(out var text)) return text;
        }
        catch { }
        return null;
    }
}

/// <summary>设备会话相关的纯校验规则，便于 ThemeChecks 直接覆盖边界条件。</summary>
public static class DeviceSessionRules
{
    public const long MaxSafeInteger = 9007199254740991L;
    // 官方限制 last_active_at <= 864e13（毫秒时间戳）；仍小于 JS 安全整数上限。
    public const long MaxTimestampMs = 8640000000000000L;

    public static bool TryReadSafeInteger(JsonNode node, out long value)
    {
        value = 0;
        try
        {
            if (node is JsonValue v && v.TryGetValue<long>(out long parsed))
            {
                if (parsed > MaxSafeInteger || parsed < -MaxSafeInteger) return false;
                value = parsed;
                return true;
            }
        }
        catch { }
        return false;
    }

    /// <summary>
    /// activate 响应校验：token 必须与当前 token 严格一致；is_active===1；
    /// device_id 非空且等于 active_device_id；expire_time 为未来安全整数毫秒时间戳。
    /// </summary>
    public static bool TryValidateActivate(JsonNode data, string currentToken, long nowMs, out long expireAtMs, out string error)
    {
        expireAtMs = 0;
        error = "";
        if (string.IsNullOrEmpty(currentToken))
        {
            error = "当前没有登录令牌";
            return false;
        }
        if (data is not JsonObject obj)
        {
            error = "激活响应为空";
            return false;
        }
        string token = DeviceLimitPayload.ReadStringExact(obj["token"]);
        if (token == null || !string.Equals(token, currentToken, StringComparison.Ordinal))
        {
            error = "激活响应令牌不匹配";
            return false;
        }
        if (!TryReadSafeInteger(obj["is_active"], out long active) || active != 1)
        {
            error = "设备未处于激活状态";
            return false;
        }
        string deviceId = DeviceLimitPayload.ReadStringExact(obj["device_id"]);
        string activeDeviceId = DeviceLimitPayload.ReadStringExact(obj["active_device_id"]);
        if (string.IsNullOrWhiteSpace(deviceId) || !string.Equals(deviceId, activeDeviceId, StringComparison.Ordinal))
        {
            error = "激活响应设备标识不一致";
            return false;
        }
        if (!TryReadSafeInteger(obj["expire_time"], out long expire) || expire <= nowMs)
        {
            error = "激活响应有效期无效";
            return false;
        }
        expireAtMs = expire;
        return true;
    }

    /// <summary>
    /// 登录受限流程（kick_ticket）remove 响应校验：
    /// is_active===1、expire_time 未来、device_id===active_device_id、
    /// 若 pending_device_id 非空则 device_id===pending_device_id、token 缺省/null 或严格等于 ticket。
    /// </summary>
    public static bool TryValidateRemoval(JsonNode data, string kickTicket, string pendingDeviceId, long nowMs, out long expireAtMs, out string error)
    {
        expireAtMs = 0;
        error = "";
        if (string.IsNullOrEmpty(kickTicket))
        {
            error = "临时凭证无效";
            return false;
        }
        if (data is not JsonObject obj)
        {
            error = "移除设备响应为空";
            return false;
        }
        if (!TryReadSafeInteger(obj["is_active"], out long active) || active != 1)
        {
            error = "设备未处于激活状态";
            return false;
        }
        if (!TryReadSafeInteger(obj["expire_time"], out long expire) || expire <= nowMs)
        {
            error = "移除设备响应有效期无效";
            return false;
        }
        string deviceId = DeviceLimitPayload.ReadStringExact(obj["device_id"]);
        string activeDeviceId = DeviceLimitPayload.ReadStringExact(obj["active_device_id"]);
        if (string.IsNullOrWhiteSpace(deviceId) || !string.Equals(deviceId, activeDeviceId, StringComparison.Ordinal))
        {
            error = "移除设备响应设备标识不一致";
            return false;
        }
        if (!string.IsNullOrEmpty(pendingDeviceId) && !string.Equals(deviceId, pendingDeviceId, StringComparison.Ordinal))
        {
            error = "移除设备响应待激活设备不一致";
            return false;
        }
        if (obj.ContainsKey("token"))
        {
            var tokenNode = obj["token"];
            if (tokenNode != null)
            {
                string token = DeviceLimitPayload.ReadStringExact(tokenNode);
                if (token == null || !string.Equals(token, kickTicket, StringComparison.Ordinal))
                {
                    error = "移除设备响应令牌不一致";
                    return false;
                }
            }
        }
        expireAtMs = expire;
        return true;
    }

    /// <summary>12004/网络错误回退设备列表校验：active_device_id 非空且非 legacy；本程序签发会话要求等于本机设备标识。</summary>
    public static bool ListShowsActiveDevice(DeviceLimitPayload payload, string expectedDeviceId, bool requireExpectedDeviceId)
    {
        if (payload == null) return false;
        string active = (payload.ActiveDeviceId ?? "").Trim();
        if (active.Length == 0 || string.Equals(active, "legacy", StringComparison.OrdinalIgnoreCase)) return false;
        if (!requireExpectedDeviceId) return true;
        return !string.IsNullOrEmpty(expectedDeviceId)
            && string.Equals(active, expectedDeviceId, StringComparison.Ordinal);
    }
}
