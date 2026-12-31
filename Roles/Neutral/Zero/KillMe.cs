using AmongUs.GameOptions;

using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Translator;

namespace TownOfHostZero.Roles.Neutral;

/// <summary>
/// キルミー / KillMe (TownOfHost_L から移植)「貴方の手で、殺して欲しくて...」
/// ・会議で自投票してから投票した人を、キルしてほしい相手に選ぶ(1 会議 1 回・会議ごとに選び直せる)
/// ・選ばれた人には、キルされることを望んでいる人がいることだけを知らせる(誰なのかは分からない)
/// ・選んだ人にキルされると単独勝利(離れた所からの爆発・ビームなどのキルも含む)
/// ・占い・霊媒ではクルーと出る
/// </summary>
public sealed class KillMe : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(KillMe),
            player => new KillMe(player),
            CustomRoles.KillMe,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Neutral,
            (int)Options.offsetId.NeuY + 3500,
            SetupOptionItem,
            "キルミー",
            "#ff6fa5"
        );
    public KillMe(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.False
    )
    {
        chosen = byte.MaxValue;
        selecting = false;
        pickedThisMeeting = false;
    }

    private static OptionItem OptionWinPriority;
    private enum OptionName
    {
        KillMeWinPriority,
    }

    /// <summary>キルしてほしい相手(次に選び直すまで変わらない)</summary>
    private byte chosen;
    /// <summary>自投票して、次の投票で相手を選ぶ所か</summary>
    private bool selecting;
    private bool pickedThisMeeting;

    private static void SetupOptionItem()
    {
        OptionWinPriority = IntegerOptionItem.Create(RoleInfo, 10, OptionName.KillMeWinPriority, new(0, 100, 1), 35, false);
    }

    // ───── 会議: 自投票 → 投票した人を選ぶ ─────
    public override void OnStartMeeting()
    {
        selecting = false;
        pickedThisMeeting = false;
    }

    public override bool CheckVoteAsVoter(PlayerControl votedFor)
    {
        if (!Player.IsAlive() || pickedThisMeeting) return true;
        if (!selecting)
        {
            if (votedFor == null || votedFor.PlayerId != Player.PlayerId) return true;
            selecting = true;
            Tell(Player, GetString("KillMeSelecting"));
            return false;
        }
        // もう一度自投票したら、普通の投票(自投票)にする
        if (votedFor != null && votedFor.PlayerId == Player.PlayerId)
        {
            selecting = false;
            return true;
        }
        if (votedFor == null)
        {
            selecting = false;
            Tell(Player, GetString("KillMeCanceled"));
            return false;
        }
        if (!votedFor.IsAlive()) return false;

        selecting = false;
        pickedThisMeeting = true;
        var before = chosen;
        chosen = votedFor.PlayerId;
        Logger.Info($"{Player.GetNameWithRole()} が {votedFor.GetNameWithRole()} にキルされたいと望んだ", nameof(KillMe));
        Tell(Player, string.Format(GetString("KillMePicked"), votedFor.GetRealName(true)));
        Tell(votedFor, GetString("KillMeWished"), GetString("KillMeWishedTitle"));
        Utils.NotifyRoles(isForMeeting: true, NoCache: true);
        if (Player.AmOwner) Modules.HostMeetingNames.MoveMark(Heart, before, chosen);
        return false;
    }

    private static void Tell(PlayerControl to, string text, string title = null)
        => Utils.SendMessageAutoSplit(text, true, Utils.ColorString(RoleInfo.RoleColor, $"【{title ?? GetString("KillMe")}】"), to.PlayerId);

    // ───── 勝利 ─────
    public override void OnMurderPlayerAsTarget(MurderInfo info)
    {
        if (!AmongUsClient.Instance.AmHost || chosen == byte.MaxValue) return;
        // 爆発・ビームなどのキルは「自分で自分をキルした」形になるので、本当にキルした人 (RealKiller) も見る
        // (GetRealKiller() は死亡の記録が付くまで空なので、直接読む)
        if (info.AttemptKiller?.PlayerId != chosen && MyState.RealKiller.Item2 != chosen) return;
        Logger.Info($"{Player.GetNameWithRole()} が望んだ相手 {Utils.GetPlayerById(chosen)?.GetNameWithRole()} にキルされたので勝利", nameof(KillMe));
        CustomWinnerHolder.SetPriorityWinner(CustomWinner.KillMe, OptionWinPriority.GetInt(), new[] { Player.PlayerId });
    }

    // ───── 表示 ─────
    private static string Heart => Utils.ColorString(RoleInfo.RoleColor, "♡");
    /// <summary>自分からは、選んだ相手に印が見える</summary>
    public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        return Is(seer) && seen.PlayerId == chosen ? Heart : "";
    }
    public override string GetSuffix(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (!isForMeeting || !Is(seer) || !Is(seen) || pickedThisMeeting || !Player.IsAlive()) return "";
        return GetString("KillMeVote").Color(RoleInfo.RoleColor);
    }

    /// <summary>占い・霊媒の結果に出す文字(クルー)</summary>
    public static string FortuneText(bool confirmCamp)
        => confirmCamp ? GetString("TeamCrewmate").Color(Palette.CrewmateBlue)
            : Utils.GetRoleName(CustomRoles.Crewmate).Color(Utils.GetRoleColor(CustomRoles.Crewmate));
}
