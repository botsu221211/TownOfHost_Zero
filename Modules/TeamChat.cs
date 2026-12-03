// 陣営チャット: TownOfHost_L の TeamChat (もとは EndlessHostRoles のインポスターチャット・ラバーズチャット) を参考に作成
using System.Collections.Generic;
using System.Linq;

using TownOfHostY.Roles.AddOns.Common;
using TownOfHostY.Roles.Core;
using static TownOfHostY.Translator;

namespace TownOfHostY.Modules;

/// <summary>
/// 陣営チャット (TOH_Zero)。同じ陣営の仲間だけに届くメッセージを送る
/// ・/tc インポスター ・/lc ラバーズ ・/jc ジャッカル ・/rdc トナカイ(覚醒したトナカイとプレゼントしたサンタ)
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

    /// <summary>コマンド名 → 陣営</summary>
    public static bool TryGetTeam(string command, out Team team)
    {
        switch (command.ToLower())
        {
            case "/tc": case "/impchat": team = Team.Impostor; return true;
            case "/lc": case "/loverschat": team = Team.Lovers; return true;
            case "/jc": case "/jackalchat": team = Team.Jackal; return true;
            case "/rdc": case "/reindeerchat": team = Team.Reindeer; return true;
        }
        team = default;
        return false;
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
    public static void Command(PlayerControl from, string[] args, Team team)
    {
        if (!AmongUsClient.Instance.AmHost || from == null) return;
        var system = Utils.ColorString(Palette.CrewmateBlue, "【陣営チャット】");
        if (Enabled == null || !Enabled.GetBool() || !TeamEnabled.TryGetValue(team, out var teamOn) || !teamOn.GetBool())
        {
            Tell(from, system, "この陣営チャットは、ホストの設定で使えなくなっています。");
            return;
        }
        if (args.Length < 2 || string.IsNullOrWhiteSpace(string.Join(" ", args.Skip(1))))
        {
            Tell(from, system, $"使い方: {args[0]} <内容>\n(先頭に /cmd を付けると、打った文がほかの人に見えません)");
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
