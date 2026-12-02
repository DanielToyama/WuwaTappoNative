using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json.Nodes;

namespace WuwatappoNative.Core;

/// <summary>一次获取事件。当前只记录开箱，合成/兑换不计入欧气。</summary>
internal sealed class AcquisitionEvent
{
    public string Id { get; set; } = "";
    public long TsMs { get; set; }
    public string Season { get; set; } = "";
    public string Source { get; set; } = "";
    public long AssetId { get; set; }
    public string Type { get; set; } = "";
    public string Rarity { get; set; } = "";
    public long ClickConsume { get; set; }
}

/// <summary>
/// 按双 UID 隔离的开箱账本。只保留当月和上月，最多 1000 条，原子写；
/// 旧用户从启用排行榜的当月起算，不解析会轮转的文本日志。
/// </summary>
internal static class AcquisitionLedgerStore
{
    static readonly object Gate = new();

    internal static string Record(
        LeaderboardIdentity identity, string source, long assetId, string type,
        string rarity, long clickConsume, long nowMs)
    {
        if (identity == null || !identity.CanParticipate || assetId <= 0) return "";
        long ts = nowMs > 0 ? nowMs : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var seasonDate = DateTimeOffset.FromUnixTimeMilliseconds(ts).ToLocalTime();
        string season = LeaderboardPolicy.SeasonId(seasonDate);
        string eventId = "";
        lock (Gate)
        {
            try
            {
                var root = ReadRoot() ?? new JsonObject { ["schema"] = 1 };
                if (root["scopes"] is not JsonObject scopes)
                {
                    scopes = new JsonObject();
                    root["scopes"] = scopes;
                }
                if (scopes[identity.Key] is not JsonObject scope)
                {
                    scope = new JsonObject { ["events"] = new JsonArray() };
                    scopes[identity.Key] = scope;
                }
                var events = scope["events"] as JsonArray;
                if (events == null)
                {
                    events = new JsonArray();
                    scope["events"] = events;
                }
                // 与其他客户端一致的来源可读格式：nat_<开箱时间ms>_<8位随机hex>。
                eventId = "nat_" + ts.ToString(CultureInfo.InvariantCulture) + "_"
                    + Guid.NewGuid().ToString("N").Substring(0, 8);
                events.Add(new JsonObject
                {
                    ["id"] = eventId,
                    ["tsMs"] = ts,
                    ["season"] = season,
                    ["source"] = source ?? "",
                    ["assetId"] = assetId,
                    ["type"] = type ?? "",
                    ["rarity"] = LeaderboardPolicy.NormalizeRarity(rarity),
                    ["clickConsume"] = Math.Max(0, clickConsume),
                });
                // 裁剪按当前真实月份，而不是事件自带时间：补写旧事件时不能把当月数据删掉。
                Trim(events, DateTimeOffset.Now);
                WriteRoot(root);
            }
            catch (Exception ex)
            {
                eventId = "";
                Log.Write("排行榜账本写入失败：" + ex.Message);
            }
        }
        return eventId;
    }

    /// <summary>按本地月份或“服务端赛季起点”读取事件；sinceMs 优先用于跨时区切月。</summary>
    internal static List<AcquisitionEvent> Events(LeaderboardIdentity identity, string season, long sinceMs = 0)
    {
        var result = new List<AcquisitionEvent>();
        if (identity == null || !identity.CanParticipate) return result;
        lock (Gate)
        {
            try
            {
                var root = ReadRoot();
                if (root?["scopes"] is not JsonObject scopes || scopes[identity.Key] is not JsonObject scope)
                    return result;
                if (scope["events"] is not JsonArray events) return result;
                string wanted = (season ?? "").Trim();
                foreach (var node in events)
                {
                    if (node is not JsonObject item) continue;
                    if (sinceMs > 0)
                    {
                        if (ReadLong(item["tsMs"]) < sinceMs) continue;
                    }
                    else if (wanted.Length > 0 && ReadString(item["season"]) != wanted) continue;
                    result.Add(new AcquisitionEvent
                    {
                        Id = ReadString(item["id"]),
                        TsMs = ReadLong(item["tsMs"]),
                        Season = ReadString(item["season"]),
                        Source = ReadString(item["source"]),
                        AssetId = ReadLong(item["assetId"]),
                        Type = ReadString(item["type"]),
                        Rarity = LeaderboardPolicy.NormalizeRarity(ReadString(item["rarity"])),
                        ClickConsume = ReadLong(item["clickConsume"]),
                    });
                }
            }
            catch (Exception ex) { Log.Write("排行榜账本读取失败：" + ex.Message); }
        }
        result.Sort((a, b) => a.TsMs.CompareTo(b.TsMs));
        return result;
    }

    internal static void Clear(LeaderboardIdentity identity)
    {
        if (identity == null) return;
        lock (Gate)
        {
            try
            {
                var root = ReadRoot();
                if (root?["scopes"] is not JsonObject scopes) return;
                if (!scopes.Remove(identity.Key)) return;
                WriteRoot(root);
            }
            catch (Exception ex) { Log.Write("排行榜账本清理失败：" + ex.Message); }
        }
    }

    static void Trim(JsonArray events, DateTimeOffset now)
    {
        string current = LeaderboardPolicy.SeasonId(now);
        string previous = LeaderboardPolicy.PreviousSeasonId(now);
        for (int i = events.Count - 1; i >= 0; i--)
        {
            if (events[i] is not JsonObject item) { events.RemoveAt(i); continue; }
            string season = ReadString(item["season"]);
            if (season != current && season != previous) events.RemoveAt(i);
        }
        while (events.Count > LeaderboardPolicy.MaxLedgerEvents)
            events.RemoveAt(0);
    }

    static JsonObject ReadRoot()
    {
        if (!File.Exists(Paths.AcquisitionLedgerFile)) return null;
        return JsonNode.Parse(File.ReadAllText(Paths.AcquisitionLedgerFile)) as JsonObject;
    }

    static void WriteRoot(JsonObject root)
    {
        Directory.CreateDirectory(Paths.Root);
        string tmp = Paths.AcquisitionLedgerFile + ".tmp";
        File.WriteAllText(tmp, root.ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = false,
        }));
        File.Move(tmp, Paths.AcquisitionLedgerFile, true);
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
}
