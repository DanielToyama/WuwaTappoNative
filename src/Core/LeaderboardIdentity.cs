using System;
using System.Globalization;

namespace WuwatappoNative.Core;

/// <summary>
/// 社区排行榜身份：Tappo 数据 ID + 游戏 UID 双 UID 自动识别，不需要用户填写。
/// 两者在正常账号上 1:1；PlayerId=0 表示尚未绑定游戏角色，此时不参与排行榜。
/// </summary>
internal sealed record LeaderboardIdentity(string Region, long TappoUserId, long GameUid, string Nickname)
{
    public bool CanParticipate => TappoUserId > 0 && GameUid > 0;
    public string Key => Region + ":" + TappoUserId.ToString(CultureInfo.InvariantCulture)
        + ":" + GameUid.ToString(CultureInfo.InvariantCulture);
    public string MaskedGameUid => Mask(GameUid);
    public string DisplayName => string.IsNullOrWhiteSpace(Nickname) ? "漂泊者" : Nickname.Trim();

    public static LeaderboardIdentity From(Settings cfg)
    {
        string region = string.Equals((cfg?.ServerRegion ?? "").Trim(), "global", StringComparison.OrdinalIgnoreCase)
            ? "global" : "cn";
        return new LeaderboardIdentity(region, cfg?.UserId ?? 0, cfg?.PlayerId ?? 0, cfg?.Nickname ?? "");
    }

    /// <summary>只保留首尾，避免在公开榜单暴露完整游戏 UID。</summary>
    internal static string Mask(long uid)
    {
        string text = uid.ToString(CultureInfo.InvariantCulture);
        if (text.Length <= 4) return new string('*', text.Length);
        int keep = Math.Min(3, text.Length - 2);
        int stars = Math.Max(2, text.Length - keep - 2);
        return text[..keep] + new string('*', stars) + text[^2..];
    }
}
