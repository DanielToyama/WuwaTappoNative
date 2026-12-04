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
    internal const int ClientSchemaVersion = 2;
    internal const double PriorK = 20.0;
    internal const double DefaultPriorMean = 3.0;
    internal const long SyncIntervalMs = 30 * 60 * 1000L;
    internal const int MaxAcceptedPerDay = 20;
    internal const long BoardRefreshMs = 30 * 60 * 1000L;
    internal const long ManualRefreshMs = 60 * 1000L;
    internal const int MaxLedgerEvents = 10000;

    // 官方开箱概率（2026-12）：绿色 90%、蓝色 9.5%、紫色 0.49%、金色 0.01%。
    internal const double CommonRate = 0.90;
    internal const double UncommonRate = 0.095;
    internal const double RareRate = 0.0049;
    internal const double EpicRate = 0.0001;

    internal static double BaselineMean =>
        CommonRate * 1 + UncommonRate * 3 + RareRate * 10 + EpicRate * 30;

    internal static double BaselineStdDev
    {
        get
        {
            double mean = BaselineMean;
            double second = CommonRate * 1 + UncommonRate * 9 + RareRate * 100 + EpicRate * 900;
            return Math.Sqrt(Math.Max(0, second - mean * mean));
        }
    }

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

    /// <summary>
    /// 欧气指数：按官方掉率计算“同等箱数下超过多少比例的玩家”，0–100。
    /// 50 = 平均，80 = 前 20%，90 = 前 10%。
    /// </summary>
    internal static double ComputeLuckIndex(int count, double sum)
    {
        if (count <= 0) return 0;
        double z = (sum - count * BaselineMean) / (BaselineStdDev * Math.Sqrt(count));
        return Math.Clamp(NormalCdf(z) * 100.0, 0, 100);
    }

    /// <summary>标准正态分布 CDF，Abramowitz & Stegun 7.1.26，误差 &lt; 1e-7。</summary>
    static double NormalCdf(double z)
    {
        double x = Math.Abs(z) / Math.Sqrt(2.0);
        double t = 1.0 / (1.0 + 0.3275911 * x);
        double erf = 1.0 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t
            - 0.284496736) * t + 0.254829592) * t * Math.Exp(-x * x);
        return 0.5 * (1.0 + (z >= 0 ? erf : -erf));
    }

    /// <summary>欧气值：同时保留旧版平滑值，供旧服务端兼容与展示。</summary>
    internal static LuckStats ComputeLuck(IEnumerable<AcquisitionEvent> events, double priorMean = DefaultPriorMean)
    {
        int count = 0;
        double sum = 0;
        int common = 0, uncommon = 0, rare = 0, epic = 0;
        if (events != null)
        {
            foreach (var item in events)
            {
                if (item == null) continue;
                count++;
                sum += WeightOf(item.Rarity);
                switch (NormalizeRarity(item.Rarity))
                {
                    case "epic": epic++; break;
                    case "rare": rare++; break;
                    case "uncommon": uncommon++; break;
                    default: common++; break;
                }
            }
        }
        double raw = count > 0 ? sum / count : 0;
        double prior = priorMean > 0 ? priorMean : DefaultPriorMean;
        double smoothed = (sum + prior * PriorK) / (count + PriorK);
        return new LuckStats(
            count, sum, raw, smoothed, ComputeLuckIndex(count, sum),
            common, uncommon, rare, epic);
    }

    internal static string NormalizeDisplayName(string name)
    {
        string text = (name ?? "").Trim();
        if (text.Length == 0) return "漂泊者";
        if (text.Length > 24) text = text[..24];
        return text;
    }
}

internal readonly record struct LuckStats(
    int Count, double Sum, double Raw, double Smoothed, double Index,
    int CommonCount, int UncommonCount, int RareCount, int EpicCount);
