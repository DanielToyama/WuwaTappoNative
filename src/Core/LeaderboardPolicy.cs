using System;
using System.Collections.Generic;
using System.Globalization;

namespace WuwatappoNative.Core;

/// <summary>
/// 排行榜的纯规则：稀有度权重、自然月赛季、最低样本、平滑、发送频率。
/// 不依赖网络，便于测试和服务端复用同一套口径。
/// </summary>
internal static class LeaderboardPolicy
{
    internal const int ConsentVersion = 1;
    internal const string AcceptedConsent = "accepted:1";
    internal const string DeclinedConsent = "declined";
    internal const int MinChests = 20;
    internal const double PriorK = 20.0;
    internal const double DefaultPriorMean = 3.0;
    internal const long SyncIntervalMs = 30 * 60 * 1000L;
    internal const int MaxAcceptedPerDay = 20;
    internal const long BoardRefreshMs = 30 * 60 * 1000L;
    internal const long ManualRefreshMs = 60 * 1000L;
    internal const int MaxLedgerEvents = 10000;

    internal static bool IsAccepted(string consent) =>
        string.Equals((consent ?? "").Trim(), AcceptedConsent, StringComparison.Ordinal);

    internal static bool IsDeclined(string consent) =>
        string.Equals((consent ?? "").Trim(), DeclinedConsent, StringComparison.Ordinal);

    /// <summary>同意按身份隔离：同机换账号不能继承上一个账号的授权。</summary>
    internal static string EffectiveConsent(Settings cfg, LeaderboardIdentity identity)
    {
        if (cfg == null || identity == null) return "";
        if (!string.Equals((cfg.LeaderboardConsentScope ?? "").Trim(), identity.Key, StringComparison.Ordinal))
            return "";
        return (cfg.LeaderboardConsent ?? "").Trim();
    }

    internal static bool EffectivePaused(Settings cfg, LeaderboardIdentity identity)
    {
        if (cfg == null || identity == null || !cfg.LeaderboardPaused) return false;
        return string.Equals((cfg.LeaderboardPausedScope ?? "").Trim(), identity.Key, StringComparison.Ordinal);
    }

    /// <summary>自然月赛季，例如 2026-11；使用服务器/本机当前时区。</summary>
    internal static string SeasonId(DateTimeOffset now) =>
        now.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    internal static string PreviousSeasonId(DateTimeOffset now) =>
        now.AddMonths(-1).ToString("yyyy-MM", CultureInfo.InvariantCulture);

    internal static string NormalizeRarity(string rarity)
    {
        string value = (rarity ?? "").Trim().ToLowerInvariant();
        return value is "epic" or "rare" or "uncommon" or "common" ? value : "common";
    }

    internal static int WeightOf(string rarity) => NormalizeRarity(rarity) switch
    {
        "epic" => 30,
        "rare" => 10,
        "uncommon" => 3,
        _ => 1,
    };

    /// <summary>欧气值：每箱加权平均，并按 K=20 向全局均值收缩，避免小样本霸榜。</summary>
    internal static LuckStats ComputeLuck(IEnumerable<AcquisitionEvent> events, double priorMean = DefaultPriorMean)
    {
        int count = 0;
        double sum = 0;
        if (events != null)
        {
            foreach (var item in events)
            {
                if (item == null) continue;
                count++;
                sum += WeightOf(item.Rarity);
            }
        }
        double raw = count > 0 ? sum / count : 0;
        double prior = priorMean > 0 ? priorMean : DefaultPriorMean;
        double smoothed = (sum + prior * PriorK) / (count + PriorK);
        return new LuckStats(count, sum, raw, smoothed);
    }

    internal static string NormalizeDisplayName(string name)
    {
        string text = (name ?? "").Trim();
        if (text.Length == 0) return "漂泊者";
        if (text.Length > 24) text = text[..24];
        return text;
    }
}

internal readonly record struct LuckStats(int Count, double Sum, double Raw, double Smoothed);
