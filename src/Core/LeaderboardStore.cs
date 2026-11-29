using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;

namespace WuwatappoNative.Core;

internal sealed class LeaderboardAccountState
{
    public string Key { get; set; } = "";
    public string Token { get; set; } = "";
    public long LastSyncMs { get; set; }
    public long LastAttemptMs { get; set; }
    public int Failures { get; set; }
    public bool Pending { get; set; }
    public string AcceptedDay { get; set; } = "";
    public int AcceptedCount { get; set; }
    public string Risk { get; set; } = "";
}

internal sealed class LeaderboardBoardCache
{
    public string Key { get; set; } = "";
    public string Board { get; set; } = "";
    public string Region { get; set; } = "";
    public string Season { get; set; } = "";
    public string Etag { get; set; } = "";
    public long FetchedAtMs { get; set; }
    public string Payload { get; set; } = "";
}

/// <summary>
/// 排行榜本地状态：匿名 token、待上报标记、频率计数与榜单缓存。
/// 文件按双 UID 分区；绝不含官方 token/Cuid/设备号。
/// </summary>
internal static class LeaderboardStore
{
    static readonly object Gate = new();

    internal static LeaderboardAccountState LoadAccount(string key)
    {
        lock (Gate)
        {
            try
            {
                var root = ReadRoot();
                if (root?["accounts"] is JsonObject accounts && accounts[key] is JsonObject item)
                {
                    return new LeaderboardAccountState
                    {
                        Key = key,
                        Token = ReadString(item["token"]),
                        LastSyncMs = ReadLong(item["lastSyncMs"]),
                        LastAttemptMs = ReadLong(item["lastAttemptMs"]),
                        Failures = (int)ReadLong(item["failures"]),
                        Pending = ReadBool(item["pending"]),
                        AcceptedDay = ReadString(item["acceptedDay"]),
                        AcceptedCount = (int)ReadLong(item["acceptedCount"]),
                        Risk = ReadString(item["risk"]),
                    };
                }
            }
            catch (Exception ex) { Log.Write("排行榜状态读取失败：" + ex.Message); }
            return new LeaderboardAccountState { Key = key };
        }
    }

    internal static void SaveAccount(LeaderboardAccountState state)
    {
        if (state == null || string.IsNullOrEmpty(state.Key)) return;
        lock (Gate)
        {
            try
            {
                var root = ReadRoot() ?? new JsonObject { ["schema"] = 1 };
                if (root["accounts"] is not JsonObject accounts)
                {
                    accounts = new JsonObject();
                    root["accounts"] = accounts;
                }
                accounts[state.Key] = new JsonObject
                {
                    ["token"] = state.Token ?? "",
                    ["lastSyncMs"] = Math.Max(0, state.LastSyncMs),
                    ["lastAttemptMs"] = Math.Max(0, state.LastAttemptMs),
                    ["failures"] = Math.Max(0, state.Failures),
                    ["pending"] = state.Pending,
                    ["acceptedDay"] = state.AcceptedDay ?? "",
                    ["acceptedCount"] = Math.Max(0, state.AcceptedCount),
                    ["risk"] = state.Risk ?? "",
                };
                WriteRoot(root);
            }
            catch (Exception ex) { Log.Write("排行榜状态写入失败：" + ex.Message); }
        }
    }

    internal static LeaderboardBoardCache LoadBoard(string key)
    {
        lock (Gate)
        {
            try
            {
                var root = ReadRoot();
                if (root?["boards"] is JsonObject boards && boards[key] is JsonObject item)
                {
                    return new LeaderboardBoardCache
                    {
                        Key = key,
                        Board = ReadString(item["board"]),
                        Region = ReadString(item["region"]),
                        Season = ReadString(item["season"]),
                        Etag = ReadString(item["etag"]),
                        FetchedAtMs = ReadLong(item["fetchedAtMs"]),
                        Payload = ReadString(item["payload"]),
                    };
                }
            }
            catch (Exception ex) { Log.Write("排行榜缓存读取失败：" + ex.Message); }
            return new LeaderboardBoardCache { Key = key };
        }
    }

    internal static void SaveBoard(LeaderboardBoardCache cache)
    {
        if (cache == null || string.IsNullOrEmpty(cache.Key)) return;
        lock (Gate)
        {
            try
            {
                var root = ReadRoot() ?? new JsonObject { ["schema"] = 1 };
                if (root["boards"] is not JsonObject boards)
                {
                    boards = new JsonObject();
                    root["boards"] = boards;
                }
                boards[cache.Key] = new JsonObject
                {
                    ["board"] = cache.Board ?? "",
                    ["region"] = cache.Region ?? "",
                    ["season"] = cache.Season ?? "",
                    ["etag"] = cache.Etag ?? "",
                    ["fetchedAtMs"] = Math.Max(0, cache.FetchedAtMs),
                    ["payload"] = cache.Payload ?? "",
                };
                WriteRoot(root);
            }
            catch (Exception ex) { Log.Write("排行榜缓存写入失败：" + ex.Message); }
        }
    }

    internal static void ClearBoards(string region)
    {
        lock (Gate)
        {
            try
            {
                var root = ReadRoot();
                if (root?["boards"] is not JsonObject boards) return;
                var stale = new List<string>();
                foreach (var pair in boards)
                {
                    if (pair.Value is JsonObject item && ReadString(item["region"]) == (region ?? ""))
                        stale.Add(pair.Key);
                }
                if (stale.Count == 0) return;
                foreach (string key in stale) boards.Remove(key);
                WriteRoot(root);
            }
            catch (Exception ex) { Log.Write("排行榜缓存清理失败：" + ex.Message); }
        }
    }

    internal static void ClearAccount(string key)
    {
        lock (Gate)
        {
            try
            {
                var root = ReadRoot();
                if (root?["accounts"] is not JsonObject accounts) return;
                if (!accounts.Remove(key)) return;
                WriteRoot(root);
            }
            catch (Exception ex) { Log.Write("排行榜状态清理失败：" + ex.Message); }
        }
    }

    static JsonObject ReadRoot()
    {
        if (!File.Exists(Paths.LeaderboardFile)) return null;
        return JsonNode.Parse(File.ReadAllText(Paths.LeaderboardFile)) as JsonObject;
    }

    static void WriteRoot(JsonObject root)
    {
        Directory.CreateDirectory(Paths.Root);
        string tmp = Paths.LeaderboardFile + ".tmp";
        File.WriteAllText(tmp, root.ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = false,
        }));
        File.Move(tmp, Paths.LeaderboardFile, true);
    }

    static string ReadString(JsonNode node)
    {
        try { return node is JsonValue value && value.TryGetValue<string>(out string s) ? s ?? "" : ""; }
        catch { return ""; }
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

    static bool ReadBool(JsonNode node)
    {
        try
        {
            if (node is JsonValue value)
            {
                if (value.TryGetValue<bool>(out bool b)) return b;
                if (value.TryGetValue<long>(out long l)) return l != 0;
            }
        }
        catch { }
        return false;
    }
}
