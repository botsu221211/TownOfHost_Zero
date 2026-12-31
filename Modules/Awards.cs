using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace TownOfHostZero.Modules;

/// <summary>
/// 称号 (TOH_Zero)
/// ・条件を満たすと称号がもらえる。称号はホストの PC に保存する(フレンドコードごと。役職図鑑と同じキー)
/// ・誰かが称号をもらったら、試合の後(ロビーに戻った後)に全員に知らせる
/// ・/award と打つと、自分の称号(もらったもの・まだのもの)が本人にだけ出る
/// 称号を増やす時は Defs に足して、もらえる所で Grant を呼ぶ
/// </summary>
public static class Awards
{
    private static readonly string FilePath = "./TOHZ_DATA/Awards.txt";
    private static readonly string Title = "<color=#ffd84d>【称号】</color>";

    public sealed class AwardDef
    {
        public string Id;       // 保存に使う名前(変えない)
        public string Name;     // 表示する名前
        public string Color;
        public string Condition; // もらえる条件(/award で出す)
        public bool Hidden;      // 隠し称号(まだの時は条件を出さない)
    }

    /// <summary>称号の一覧(並びは /award の表示順)</summary>
    public static readonly AwardDef[] Defs =
    {
        new() { Id = "ZeroDoctor", Name = "Zero博士", Color = "#ff5ce1", Condition = "役職図鑑を 100 個埋める" },
        // 統計でもらえる称号(PlayerStats.AwardRules で条件を見ている。数を変える時は両方直す)
        new() { Id = "StatsVeteran", Name = "歴戦の船乗り", Color = "#7fd4ff", Condition = "試合を 500 回終える" },
        new() { Id = "StatsResident", Name = "宇宙の住人", Color = "#4a7dff", Condition = "試合を 2000 回終える" },
        new() { Id = "StatsWinner", Name = "常勝の星", Color = "#ffd84d", Condition = "300 回勝つ" },
        new() { Id = "StatsStreak", Name = "無敗の快進撃", Color = "#ff9f1c", Condition = "10 連勝する" },
        new() { Id = "StatsCrew", Name = "船の守り手", Color = "#8cffff", Condition = "クルー陣営で 300 回勝つ" },
        new() { Id = "StatsImpostor", Name = "闇の支配者", Color = "#ff1919", Condition = "インポスター陣営で 150 回勝つ" },
        new() { Id = "StatsNeutral", Name = "孤高の勝者", Color = "#c08cff", Condition = "第三陣営で 50 回勝つ" },
        new() { Id = "StatsTriad", Name = "三界の覇者", Color = "#ffffff", Condition = "クルー・インポスター・第三陣営のすべてで 100 回ずつ勝つ" },
        new() { Id = "StatsKiller", Name = "血塗られた手", Color = "#b3001b", Condition = "合計 300 キルする" },
        new() { Id = "StatsMassacre", Name = "殺戮の夜", Color = "#8b0000", Condition = "1 試合で 6 キルする" },
        new() { Id = "StatsSurvivor", Name = "不沈の生還者", Color = "#5be37d", Condition = "最後まで生き残った試合が 300 回" },
        new() { Id = "StatsWorker", Name = "船一番の働き者", Color = "#f5f5a0", Condition = "タスクを 3000 個終える" },
        new() { Id = "StatsExiled", Name = "追放の常連", Color = "#9e9e9e", Condition = "100 回追放される" },
        // 期間限定(12月だけ): 隠しコマンド /christmas (今は使えない。持っている人のために残している)
        new() { Id = "ChristmasVisitor", Name = "聖夜の訪問者", Color = "#3cc85a", Condition = "期間限定の隠し称号", Hidden = true },
    };
    private static AwardDef Find(string id) => Defs.FirstOrDefault(d => d.Id == id);
    private static string Colored(AwardDef d) => Utils.ColorString(ColorFromHex(d.Color), $"《{d.Name}》");
    private static UnityEngine.Color ColorFromHex(string hex)
        => UnityEngine.ColorUtility.TryParseHtmlString(hex, out var c) ? c : UnityEngine.Color.white;

    private sealed class Entry
    {
        public string Name = "";
        public readonly HashSet<string> Awards = new();
    }
    private static Dictionary<string, Entry> entries;
    /// <summary>試合の後に全員に知らせる(名前, 称号)</summary>
    private static readonly List<(string name, AwardDef award)> pending = new();
    public static bool HasPending => pending.Count > 0;

    /******** 保存 ********/

    private static void EnsureLoaded()
    {
        if (entries != null) return;
        entries = new();
        try
        {
            if (!File.Exists(FilePath)) return;
            foreach (var line in File.ReadAllLines(FilePath))
            {
                // キー<TAB>名前<TAB>称号,称号,...
                var parts = line.Split('\t');
                if (parts.Length < 3 || parts[0] == "") continue;
                var e = new Entry { Name = parts[1] };
                foreach (var a in parts[2].Split(',', StringSplitOptions.RemoveEmptyEntries)) e.Awards.Add(a);
                entries[parts[0]] = e;
            }
        }
        catch (Exception ex)
        {
            Logger.Warn($"称号の読み込みに失敗: {ex.Message}", nameof(Awards));
        }
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory("./TOHZ_DATA");
            File.WriteAllLines(FilePath, entries.Select(kv =>
                $"{kv.Key}\t{kv.Value.Name.Replace('\t', ' ')}\t{string.Join(",", kv.Value.Awards)}"));
            Logger.Info($"称号を保存 ({entries.Count}人分)", nameof(Awards));
        }
        catch (Exception ex)
        {
            Logger.Warn($"称号の保存に失敗: {ex.Message}", nameof(Awards));
        }
    }

    /// <summary>称号を渡す(ホスト)。もう持っていれば何もしない。初めてなら保存して、試合の後の全員へのお知らせに積む</summary>
    public static bool Grant(string key, string playerName, string awardId)
    {
        if (key == null || Find(awardId) is not AwardDef def) return false;
        EnsureLoaded();
        if (!entries.TryGetValue(key, out var e)) entries[key] = e = new Entry();
        if (!string.IsNullOrEmpty(playerName)) e.Name = playerName;
        if (!e.Awards.Add(awardId)) return false;
        Save();
        pending.Add((e.Name, def));
        Logger.Info($"{e.Name} が称号「{def.Name}」を獲得", nameof(Awards));
        return true;
    }

    /// <summary>試合の後(ロビー)に、称号をもらった人を全員に知らせる</summary>
    public static void SendPendingNotices()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        if (!RoleCollection.AwardsAnnounce) { pending.Clear(); return; }
        foreach (var (name, def) in pending)
            Utils.SendMessageAutoSplit($"<size=130%>{name}さんが称号 {Colored(def)} を獲得しました！！</size>\nおめでとうございます！", true, Title);
        pending.Clear();
    }

    /******** /christmas (期間限定の隠しコマンド) ********/
    // 2026-12-06: 「野良はチャットが荒れる」という声があり、隠しコマンドはやめた(ChatCommandPatch の case を外した)。
    // 称号「聖夜の訪問者」は、もう持っている人のために残している。戻す時は ChatCommandPatch に case "/christmas" を足す

    /// <summary>12月だけ使える</summary>
    public static bool IsChristmasSeason => DateTime.Now.Month == 12;

    /// <summary>/christmas: 称号「聖夜の訪問者」をもらう。期間外は何も起きない(ふつうの発言と同じに見せる)</summary>
    public static bool ChristmasCommand(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || player == null || !IsChristmasSeason) return false;
        if (!RoleCollection.AwardsEnabled) return false;
        var key = RoleCollection.KeyOf(player);
        if (key == null)
        {
            Utils.SendMessageAutoSplit("フレンドコードが取れないため、称号を記録できません。", true, Title, player.PlayerId);
            return true;
        }
        if (Grant(key, RoleCollection.PlainName(player), "ChristmasVisitor"))
        {
            Utils.SendMessageAutoSplit($"メリークリスマス！\n隠し称号 {Colored(Find("ChristmasVisitor"))} を手に入れました！", true, Title, player.PlayerId);
            // ロビーならすぐ全員に知らせる(試合中なら試合の後)
            if (GameStates.IsLobby) SendPendingNotices();
        }
        else Utils.SendMessageAutoSplit($"メリークリスマス！\n{Colored(Find("ChristmasVisitor"))} はもう持っています。", true, Title, player.PlayerId);
        return true;
    }

    /******** /award ********/

    /// <summary>その人の称号の数 (/me 用)</summary>
    public static (int got, int total) CountOf(string key)
    {
        EnsureLoaded();
        var got = key != null && entries.TryGetValue(key, out var e) ? Defs.Count(d => e.Awards.Contains(d.Id)) : 0;
        return (got, Defs.Length);
    }

    /// <summary>/award: 自分の称号の一覧(本人にだけ)</summary>
    public static void Show(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        if (!RoleCollection.AwardsEnabled)
        {
            Utils.SendMessageAutoSplit("称号はオフになっています。", true, Title, player.PlayerId);
            return;
        }
        EnsureLoaded();
        var key = RoleCollection.KeyOf(player);
        // 前から条件を満たしていた人にも渡す(お知らせは試合の後)
        RoleCollection.CheckAwards(player);
        PlayerStats.CheckAwards(player);
        if (GameStates.IsLobby && HasPending) SendPendingNotices();
        var mine = key != null && entries.TryGetValue(key, out var e) ? e.Awards : new HashSet<string>();

        var have = Defs.Where(d => mine.Contains(d.Id)).ToList();
        var sb = new StringBuilder();
        sb.Append($"{RoleCollection.PlainName(player)} さんの称号　{have.Count}/{Defs.Length}");
        sb.Append(have.Count == 0 ? "\n(まだありません)" : "\n" + string.Join("\n", have.Select(Colored)));
        var notYet = Defs.Where(d => !mine.Contains(d.Id)).ToList();
        if (notYet.Count > 0)
        {
            sb.Append("\n\n<color=#aaaaaa>■ まだの称号</color>");
            foreach (var d in notYet) sb.Append($"\n<color=#aaaaaa>《？？？》 … {(d.Hidden ? "ひみつ" : d.Condition)}</color>");
        }
        if (key == null) sb.Append("\n\n<color=#ff8080>フレンドコードが取れないため、称号を記録できません。</color>");
        Utils.SendMessageAutoSplit(sb.ToString(), true, Title, player.PlayerId);
    }
}
