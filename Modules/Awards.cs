using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace TownOfHostY.Modules;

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
        // 期間限定(12月だけ): 隠しコマンド /christmas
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
