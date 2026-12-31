using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// 試合のハイライト (TOH_Zero・MOD の設定「統計」の下でオンオフ)
/// ・試合が終わったら「MVP (一番キルした人)」「働き者 (一番タスクを終えた人)」「一番惜しかった人 (負けた側で最後まで粘った人)」を決め、
///   ロビーに戻った後に全員に出す
/// ・数える試合は統計(/stats)と同じ: 通常モード・4 人以上・引き分け(廃村)以外
/// </summary>
public static class MatchHighlights
{
    private static readonly string Title = "<color=#ffb347>【今日のハイライト】</color>";
    private const int MinPlayers = 4;
    private static OptionItem OptEnabled;
    private static string pendingText;
    private static bool scheduled;

    public static void SetupCustomOption(int id)
    {
        OptEnabled = BooleanOptionItem.Create(id, "MatchHighlightsEnabled", true, TabGroup.ModMainSettings, false)
            .SetGameMode(CustomGameMode.All);
    }
    public static bool Enabled => OptEnabled?.GetBool() ?? true;

    private static string Who(PlayerControl pc, CustomRoles role)
        => $"{RoleCollection.PlainName(pc)} ({Utils.ColorString(Utils.GetRoleColor(role), Utils.GetRoleName(role))})";

    /// <summary>試合が終わって勝った人(Main.winnerList)が決まった後に呼ぶ(ホスト)</summary>
    public static void OnGameEnd()
    {
        ReplayLog.Save();
        pendingText = null;
        if (!AmongUsClient.Instance.AmHost || !Enabled) return;
        try
        {
            if (Options.CurrentGameMode != CustomGameMode.Standard) return;
            if (CustomWinnerHolder.WinnerTeam is CustomWinner.Draw or CustomWinner.None) return;
            var list = Main.AllPlayerControls
                .Where(pc => pc != null && pc.Data != null && !pc.Data.Disconnected && !CustomNetObject.Is(pc))
                .Select(pc => (pc, state: PlayerState.GetByPlayerId(pc.PlayerId)))
                .Where(x => x.state != null && x.state.GetNowMainRole() != CustomRoles.GM)
                .Select(x => (x.pc, x.state, role: x.state.GetNowMainRole(), win: Main.winnerList.Contains(x.pc.PlayerId),
                    kills: x.state.GetKillCount(ExcludeSelfKill: true),
                    tasks: x.state.taskState != null && x.state.taskState.hasTasks ? x.state.taskState.CompletedTasksCount : 0))
                .ToList();
            if (list.Count < MinPlayers) return;

            var lines = new List<string>();
            // MVP: 一番キルした人 (同じなら勝った人)
            var mvp = list.Where(x => x.kills > 0).OrderByDescending(x => x.kills).ThenByDescending(x => x.win).FirstOrDefault();
            if (mvp.pc != null) lines.Add($"<color=#ffd84d>★</color> MVP … {Who(mvp.pc, mvp.role)}　<color=#ffd84d>{mvp.kills}</color> キル");
            // 働き者: 一番タスクを終えた人 (MVP の人は除く)
            var worker = list.Where(x => x.tasks > 0 && x.pc != mvp.pc).OrderByDescending(x => x.tasks).ThenByDescending(x => x.win).FirstOrDefault();
            if (worker.pc != null) lines.Add($"<color=#7dffa8>★</color> 働き者 … {Who(worker.pc, worker.role)}　タスク <color=#ffd84d>{worker.tasks}</color> 個");
            // 一番惜しかった人: 負けた側で最後まで生き残った人。いなければ、負けた側で一番最後に倒れた人
            var losers = list.Where(x => !x.win && x.pc != mvp.pc && x.pc != worker.pc).ToList();
            var aliveLoser = losers.Where(x => !x.state.IsDead).OrderByDescending(x => x.kills + x.tasks).FirstOrDefault();
            if (aliveLoser.pc != null)
                lines.Add($"<color=#8fc7ff>★</color> 一番惜しかった人 … {Who(aliveLoser.pc, aliveLoser.role)}　最後まで生き残ったけど、あと一歩…");
            else
            {
                var lastDown = losers.Where(x => x.state.IsDead && x.state.RealKiller.Item1 != DateTime.MinValue)
                    .OrderByDescending(x => x.state.RealKiller.Item1).FirstOrDefault();
                if (lastDown.pc != null) lines.Add($"<color=#8fc7ff>★</color> 一番惜しかった人 … {Who(lastDown.pc, lastDown.role)}　最後まで粘ったけど倒れた…");
            }
            if (lines.Count == 0) return;
            pendingText = string.Join("\n", lines);
            Logger.Info($"ハイライト: {pendingText.RemoveHtmlTags().Replace("\n", " / ")}", nameof(MatchHighlights));
        }
        catch (Exception ex)
        {
            Logger.Warn($"ハイライトを作れなかった: {ex}", nameof(MatchHighlights));
            pendingText = null;
        }
    }

    /// <summary>ホストがロビーに戻った時に呼ぶ。試合結果の後に全員に出す</summary>
    public static void OnHostReturnedToLobby()
    {
        if (!AmongUsClient.Instance.AmHost || scheduled || pendingText == null) return;
        scheduled = true;
        // 試合結果(入ってきた人ごとに 3 秒後)の後、図鑑・称号のお知らせ(8 秒後)の前
        _ = new LateTask(() =>
        {
            scheduled = false;
            var text = pendingText;
            pendingText = null;
            if (text == null || !GameStates.IsLobby) return;
            Utils.SendMessageAutoSplit(text, true, Title);
        }, 6f, "MatchHighlights.LobbyNotice");
    }
}
