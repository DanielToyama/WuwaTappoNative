using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json.Nodes;
using WuwatappoNative.Assets;

namespace WuwatappoNative.Core;

internal sealed class LeaderboardCollectionSnapshot
{
    public List<long> AssetIds { get; } = new();
    public string CatalogVersion { get; set; } = "";
    public LeaderboardCollectionStats Stats { get; set; } = new();
}

internal sealed class LeaderboardCollectionStats
{
    public double Percent { get; set; }
    public int OwnedCount { get; set; }
    public int TotalCount { get; set; }
    public double OwnedWeight { get; set; }
    public double TotalWeight { get; set; }
    public Dictionary<string, LeaderboardTypeStats> Types { get; } = new();
    public Dictionary<string, LeaderboardRarityStats> Rarities { get; } = new();
}

internal sealed class LeaderboardTypeStats
{
    public double Percent { get; set; }
    public int OwnedCount { get; set; }
    public int TotalCount { get; set; }
    public double OwnedWeight { get; set; }
    public double TotalWeight { get; set; }
}

internal sealed class LeaderboardRarityStats
{
    public int OwnedCount { get; set; }
    public int TotalCount { get; set; }
    public double OwnedWeight { get; set; }
    public double TotalWeight { get; set; }
}

/// <summary>
/// 从官方背包快照生成收集榜数据。上传只包含拥有物品 id 与图鉴版本；
/// 本地预览同时按当前目录计算完成度，服务端会用自己的图鉴重新计算。
/// </summary>
internal static class CollectionSnapshotBuilder
{
    static readonly string[] Types = { "character_skin", "accessory", "emote" };

    internal static LeaderboardCollectionSnapshot Build(JsonArray bag, Catalog catalog)
    {
        var snapshot = new LeaderboardCollectionSnapshot
        {
            CatalogVersion = catalog?.AssetsJsonTs > 0
                ? catalog.AssetsJsonTs.ToString(CultureInfo.InvariantCulture) : "",
        };
        var owned = new HashSet<long>();
        var ownedType = new Dictionary<long, string>();
        var ownedRarity = new Dictionary<long, string>();
        if (bag != null)
        {
            foreach (var node in bag)
            {
                if (node is not JsonObject item) continue;
                long id = ReadLong(item["asset_id"]);
                if (id <= 0 || !owned.Add(id)) continue;
                string type = ReadString(item["asset_type"]);
                ownedType[id] = type;
                ownedRarity[id] = LeaderboardPolicy.NormalizeRarity(ReadString(item["rarity"]));
            }
        }
        snapshot.AssetIds.AddRange(owned);
        snapshot.AssetIds.Sort();

        var stats = snapshot.Stats;
        stats.OwnedCount = owned.Count;
        foreach (long id in owned)
        {
            string rarity = CatalogRarity(catalog, id, ownedRarity.TryGetValue(id, out var bagRarity) ? bagRarity : "common");
            stats.OwnedWeight += LeaderboardPolicy.WeightOf(rarity);
            AddRarity(stats, rarity, owned: true, LeaderboardPolicy.WeightOf(rarity));
        }

        foreach (string type in Types)
        {
            var typeStats = new LeaderboardTypeStats();
            if (catalog != null)
            {
                foreach (var entry in catalog.All(type))
                {
                    typeStats.TotalCount++;
                    string rarity = CatalogRarity(catalog, entry.Id, entry.Rarity);
                    int weight = LeaderboardPolicy.WeightOf(rarity);
                    typeStats.TotalWeight += weight;
                    stats.TotalCount++;
                    stats.TotalWeight += weight;
                    AddRarity(stats, rarity, owned: false, weight);
                }
            }
            foreach (long id in owned)
            {
                if (!ownedType.TryGetValue(id, out string itemType) || itemType != type) continue;
                typeStats.OwnedCount++;
                string rarity = CatalogRarity(catalog, id, ownedRarity.TryGetValue(id, out var r) ? r : "common");
                typeStats.OwnedWeight += LeaderboardPolicy.WeightOf(rarity);
            }
            typeStats.Percent = typeStats.TotalCount > 0
                ? Math.Clamp((double)typeStats.OwnedCount / typeStats.TotalCount * 100, 0, 100) : 0;
            stats.Types[type] = typeStats;
        }
        stats.Percent = stats.TotalCount > 0
            ? Math.Clamp((double)stats.OwnedCount / stats.TotalCount * 100, 0, 100) : 0;
        return snapshot;
    }

    static void AddRarity(LeaderboardCollectionStats stats, string rarity, bool owned, double weight)
    {
        if (!stats.Rarities.TryGetValue(rarity, out var item))
        {
            item = new LeaderboardRarityStats();
            stats.Rarities[rarity] = item;
        }
        if (owned)
        {
            item.OwnedCount++;
            item.OwnedWeight += weight;
        }
        else
        {
            item.TotalCount++;
            item.TotalWeight += weight;
        }
    }

    static string CatalogRarity(Catalog catalog, long id, string fallback)
    {
        if (catalog != null && catalog.Rarities.TryGetValue(id, out string rarity) && !string.IsNullOrWhiteSpace(rarity))
            return LeaderboardPolicy.NormalizeRarity(rarity);
        return LeaderboardPolicy.NormalizeRarity(fallback);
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
