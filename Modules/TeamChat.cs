// 陣営チャット: TownOfHost_L の TeamChat (もとは EndlessHostRoles のインポスターチャット・ラバーズチャット) を参考に作成
using System.Collections.Generic;
using System.Linq;

using TownOfHostY.Roles.AddOns.Common;
using TownOfHostY.Roles.Core;
using static TownOfHostY.Translator;

namespace TownOfHostY.Modules;

/// <summary>
/// 陣営チャット (TOH_Zero)。同じ陣営の仲間だけに届くメッセージを送る
/// ・/tc: 陣営の秘匿。打った人の陣営(インポスター・ジャッカル・トナカイ(覚醒したトナカイとプレゼントしたサンタ))の仲間に届く
/// ・/lc: ラバーズの秘匿。陣営とは別に付くもの(ラバーズ)は分ける。陣営の仲間には届かない
/// ・前のコマンド(/impchat ・/jc ・/rdc など)も /tc と同じに動く
/// ・先頭に /cmd を付けると(/cmd tc ...)、打った文がほかの人に見えない
/// ・会議中だけ(設定でタスク中も)、生きている人だけ使える
/// </summary>
public static class TeamChat
{
    public static OptionItem Enabled;
    public static OptionItem AllowInTask;
    private static readonly Dictionary<Team, OptionItem> TeamEnabled = new();

    public enum Team { Impostor, Lovers, Jackal, Reindeer }

    private static readonly (Team team, string option, string title, string color)[] Teams =
    {
        (Team.Impostor, "TeamChatImpostor", "インポスターチャット", "#ff1919"),
        (Team.Lovers, "TeamChatLovers", "ラバーズチャット", "#ff6be4"),
        (Team.Jackal, "TeamChatJackal", "ジャッカルチャット", "#00b4eb"),
        (Team.Reindeer, "TeamChatReindeer", "トナカイチャット", "#c0392b"),
    };

    public static void SetupCustomOption(int id)
    {
        TeamEnabled.Clear();
        Enabled = BooleanOptionItem.Create(id, "TeamChat", false, TabGroup.ModMainSettings, true)
            .SetColor(Palette.ImpostorRed)
            .SetGameMode(CustomGameMode.Standard);
        var i = 1;
        foreach (var (team, option, _, _) in Teams)
        {
            TeamEnabled[team] = BooleanOptionItem.Create(id + i++, option, true, TabGroup.ModMainSettings, true)
                .SetParent(Enabled)
                .SetGameMode(CustomGameMode.Standard);
        }
        AllowInTask = BooleanOptionItem.Create(id + 10, "TeamChatInTask", false, TabGroup.ModMainSettings, true)
            .SetParent(Enabled)
            .SetGameMode(CustomGameMode.Standard);
    }

    /// <summary>コマンド名 → 秘匿の種類。陣営の秘匿(/tc)は null(打った人の陣営で決める)、ラバーズは Lovers</summary>
    public static bool TryGetTeam(string command, out Team? team)
    {
        switch (command.ToLower())
        {
            case "/tc": case "/teamchat":
            case "/impchat": case "/jc": case "/jackalchat": case "/rdc": case "/reindeerchat":
                team = null; return true;
            case "/lc": case "/loverschat": team = Team.Lovers; return true;
        }
        team = default;
        return false;
    }

    /// <summary>陣営の秘匿(/tc)で、打った人がどの陣営か(陣営チャットの無い人は null)</summary>
    private static Team? TeamOf(PlayerControl pc)
    {
        foreach (var t in new[] { Team.Impostor, Team.Jackal, Team.Reindeer })
            if (IsMember(pc, t)) return t;
        return null;
    }

    private static bool IsMember(PlayerControl pc, Team team) => pc != null && team switch
    {
        // マッドメイトはインポスターが分からないので入れない
        Team.Impostor => pc.GetCustomRole().GetCustomRoleTypes() == CustomRoleTypes.Impostor && pc.Is(CountTypes.Impostor),
        Team.Lovers => Lovers.playersList.Any(p => p != null && p.PlayerId == pc.PlayerId),
        Team.Jackal => pc.Is(CountTypes.Jackal),
        Team.Reindeer => pc.Is(CountTypes.Reindeer),
        _ => false,
    };

    private static void Tell(PlayerControl to, string title, string text)
        => Utils.SendMessageAutoSplit(text, true, title, to.PlayerId);

    /// <summary>/tc などを受け取った時に呼ぶ(ホストの画面で動く)。args[0] がコマンド、args[1..] が本文</summary>
    public static void Command(PlayerControl from, string[] args, Team? kind)
    {
        if (!AmongUsClient.Instance.AmHost || from == null) return;
        var system = Utils.ColorString(Palette.CrewmateBlue, "【陣営チャット】");
        if (kind == null && Enabled != null && Enabled.GetBool() && TeamOf(from) == null && GameStates.IsInGame)
        {
            Tell(from, system, Lovers.playersList.Any(p => p != null && p.PlayerId == from.PlayerId)
                ? "あなたの陣営には陣営チャットがありません。\n(ラバーズの相手には /lc で送れます)"
                : "あなたの陣営には陣営チャットがありません。");
            return;
        }
        var team = kind ?? TeamOf(from) ?? Team.Impostor;
        if (Enabled == null || !Enabled.GetBool() || !TeamEnabled.TryGetValue(team, out var teamOn) || !teamOn.GetBool())
        {
            Tell(from, system, "この陣営チャットは、ホストの設定で使えなくなっています。");
            return;
        }
        if (args.Length < 2 || string.IsNullOrWhiteSpace(string.Join(" ", args.Skip(1))))
        {
            Tell(from, system, $"使い方: {(team == Team.Lovers ? "/lc" : "/tc")} <内容>\n(先頭に /cmd を付けると、打った文がほかの人に見えません)");
            return;
        }
        var inTask = AllowInTask != null && AllowInTask.GetBool();
        if (!GameStates.IsInGame || !(GameStates.IsMeeting || (inTask && GameStates.IsInTask)) || !from.IsAlive())
        {
            Tell(from, system, inTask ? "生きている間だけ使えます。" : "生きている間の会議中だけ使えます。");
            return;
        }
        if (!IsMember(from, team))
        {
            Tell(from, system, "あなたはこの陣営ではありません。");
            return;
        }
        var members = Main.AllAlivePlayerControls.Where(pc => IsMember(pc, team)).ToList();
        if (members.Count < 2)
        {
            Tell(from, system, "生きている仲間がいません。");
            return;
        }
        var info = Teams.First(t => t.team == team);
        // リッチテキストタグで表示を偽装されないよう < > を無効化
        var text = string.Join(" ", args.Skip(1)).Replace("<", "＜").Replace(">", "＞");
        var title = $"<color={info.color}>{info.title}({from.GetRealName(true)})</color>";
        // 内容はログに残さない(秘匿のため)
        Logger.Info($"陣営チャット({team}): {from.PlayerId} → {members.Count - 1}人", nameof(TeamChat));
        foreach (var to in members) Tell(to, title, text);
    }
}
