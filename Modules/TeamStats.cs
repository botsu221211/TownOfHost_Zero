using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// 陣営ごとの勝率 (TOH_Zero)
/// ・試合が終わるたびに、クルー・インポスター(マッド含む)・ニュートラルが「その試合にいたか」「勝ったか」を数えて、ホストの PC に保存する
///   人数(〜8人・9〜12人・13人〜)ごとにも分けて数える。ゲームバランスの調整に使う
/// ・/teamstats (/陣営統計・/ts) と打つと、打った人にだけ出る(だれでも使える。記録はホストの PC のもの)
/// ・数える試合は統計(/stats)と同じ: 通常モード・4人以上・引き分け(廃村)以外
/// </summary>
public static class TeamStats
{
    private static readonly string FilePath = "./TOHZ_DATA/TeamStats.txt";
    private static readonly string Title = "<color=#7fd4ff>【陣営の勝率】</color>";
    private const int MinPlayers = 4;

    private static readonly (string key, string name)[] Teams =
    {
        ("crew", "<color=#8cffff>クルー陣営</color>"),
        ("imp", "<color=#ff1919>インポスター陣営</color>"),
        ("neu", "<color=#ffa500>ニュートラル</color>"),
    };
    private static readonly (string key, string name)[] Sizes =
    {
        ("all", "全体"),
        ("s", "〜8人"),
        ("m", "9〜12人"),
        ("l", "13人〜"),
    };

    /// <summary>[陣営|人数, (試合数, 勝利数)]</summary>
    private static Dictionary<string, (int games, int wins)> data;

    private static void EnsureLoaded()
    {
        if (data != null) return;
        data = new();
        try
        {
            if (!File.Exists(FilePath)) return;
            foreach (var line in File.ReadAllLines(FilePath))
            {
                // 陣営|人数<TAB>試合数<TAB>勝利数
                var p = line.Split('\t');
                if (p.Length < 3 || !int.TryParse(p[1], out var g) || !int.TryParse(p[2], out var w)) continue;
                data[p[0]] = (g, w);
            }
            Logger.Info($"陣営の勝率を読み込み ({data.Count}件)", nameof(TeamStats));
        }
        catch (Exception ex)
        {
            Logger.Warn($"陣営の勝率の読み込みに失敗: {ex.Message}", nameof(TeamStats));
        }
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory("./TOHZ_DATA");
            File.WriteAllLines(FilePath, data.Select(kv => $"{kv.Key}\t{kv.Value.games}\t{kv.Value.wins}"));
            Logger.Info($"陣営の勝率を保存 ({data.Count}件)", nameof(TeamStats));
        }
        catch (Exception ex)
        {
            Logger.Warn($"陣営の勝率の保存に失敗: {ex.Message}", nameof(TeamStats));
        }
    }

    private static string TeamOf(CustomRoles role)
        => role.IsImpostorTeam() ? "imp" : role.IsNeutral() ? "neu" : "crew";

    private static string SizeOf(int players) => players <= 8 ? "s" : players <= 12 ? "m" : "l";

    /// <summary>試合が終わって勝った人(Main.winnerList)が決まった後に呼ぶ(ホスト)</summary>
    public static void OnGameEnd()
    {
        if (!AmongUsClient.Instance.AmHost || !PlayerStats.Enabled) return;
        try
        {
            if (Options.CurrentGameMode != CustomGameMode.Standard) return;
            if (CustomWinnerHolder.WinnerTeam is CustomWinner.Draw or CustomWinner.None) return;
            var players = Main.AllPlayerControls
                .Where(pc => pc != null && pc.Data != null && !pc.Data.Disconnected && !CustomNetObject.Is(pc))
                .Where(pc => PlayerState.GetByPlayerId(pc.PlayerId)?.GetNowMainRole() is not (null or CustomRoles.GM))
                .ToList();
            if (players.Count < MinPlayers) return;
            EnsureLoaded();

            // その試合にいた陣営と、勝った陣営
            var present = new HashSet<string>();
            var won = new HashSet<string>();
            foreach (var pc in players)
            {
                // ラバーズ・宿敵は陣営の勝ちに入らないので、陣営の数には入れない
                if (pc.Is(CustomRoles.Lovers) || pc.Is(CustomRoles.Archenemy)) continue;
                var team = TeamOf(PlayerState.GetByPlayerId(pc.PlayerId).GetNowMainRole());
                present.Add(team);
                if (Main.winnerList.Contains(pc.PlayerId)) won.Add(team);
            }
            var size = SizeOf(players.Count);
            foreach (var team in present)
            {
                foreach (var s in new[] { "all", size })
                {
                    var key = $"{team}|{s}";
                    var (g, w) = data.TryGetValue(key, out var v) ? v : (0, 0);
                    data[key] = (g + 1, w + (won.Contains(team) ? 1 : 0));
                }
            }
            Save();
            Logger.Info($"陣営の勝率を記録: いた {string.Join(",", present)} / 勝ち {string.Join(",", won)} ({players.Count}人)", nameof(TeamStats));
        }
        catch (Exception ex)
        {
            Logger.Warn($"陣営の勝率の記録に失敗: {ex}", nameof(TeamStats));
        }
    }

    /// <summary>/teamstats: 陣営ごとの勝率(打った人にだけ)</summary>
    public static void Show(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        EnsureLoaded();
        if (data.Count == 0)
        {
            Utils.SendMessageAutoSplit($"まだ記録がありません。\n({MinPlayers}人以上の試合を終えると数え始めます)", true, Title, player.PlayerId);
            return;
        }
        static string Rate(int wins, int games) => games == 0 ? "-" : $"{wins * 100.0 / games:0.0}%";
        var sb = new StringBuilder();
        foreach (var (size, sizeName) in Sizes)
        {
            if (!Teams.Any(t => data.ContainsKey($"{t.key}|{size}"))) continue;
            if (sb.Length > 0) sb.Append("\n\n");
            sb.Append($"<color=#ffd84d>■ {sizeName}</color>");
            foreach (var (team, teamName) in Teams)
            {
                if (!data.TryGetValue($"{team}|{size}", out var v)) continue;
                sb.Append($"\n{teamName} {v.games}試合 {v.wins}勝 ({Rate(v.wins, v.games)})");
            }
        }
        sb.Append("\n\n<size=80%><color=#aaaaaa>その陣営がいた試合のうち、勝った割合です(引き分け・廃村は数えません)</color></size>");
        Utils.SendMessageAutoSplit(sb.ToString(), true, Title, player.PlayerId);
    }
}
