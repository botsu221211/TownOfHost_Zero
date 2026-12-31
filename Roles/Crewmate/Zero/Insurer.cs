using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Modules;
using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Translator;

namespace TownOfHostZero.Roles.Crewmate;

/// <summary>
/// 保険屋 / Insurer 「もしもの時に、備えあり」
/// ・会議で自投票してから投票した人に保険をかける(1 会議 1 人・普通の投票には数えない)
/// ・その人が次のターン中に、ほかの人にキルされると、次の会議の始めに保険金が出て、試合が終わるまで自分の票が増える
/// ・追放・自殺・後追い・道連れ・切断・会議中の死亡では出ない。同じターンに保険屋も死ぬと出ない
/// </summary>
public sealed class Insurer : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Insurer),
            player => new Insurer(player),
            CustomRoles.Insurer,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            (int)Options.offsetId.CrewY + 3700,
            SetupOptionItem,
            "保険屋",
            "#4FB3A5"
        );
    public Insurer(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        usesLeft = OptionUses.GetInt();
        CustomRoleManager.OnMurderPlayerOthers.Add(OnMurderPlayerOthers);
    }

    private static OptionItem OptionUses;
    private static OptionItem OptionVotesPerPay;
    private static OptionItem OptionMaxVotes;
    private static OptionItem OptionAllowRepeat;
    private static OptionItem OptionNotifyTarget;
    private static OptionItem OptionNotifyAll;
    private static OptionItem OptionNeedTasks;
    private static OptionItem OptionTaskCount;
    private enum OptionName
    {
        InsurerUses,
        InsurerVotesPerPay,
        InsurerMaxVotes,
        InsurerAllowRepeat,
        InsurerNotifyTarget,
        InsurerNotifyAll,
        InsurerNeedTasks,
        InsurerTaskCount,
    }

    private static void SetupOptionItem()
    {
        OptionUses = IntegerOptionItem.Create(RoleInfo, 10, OptionName.InsurerUses, new(1, 15, 1), 3, false)
            .SetValueFormat(OptionFormat.Times);
        OptionVotesPerPay = IntegerOptionItem.Create(RoleInfo, 11, OptionName.InsurerVotesPerPay, new(1, 5, 1), 1, false)
            .SetValueFormat(OptionFormat.Votes);
        OptionMaxVotes = IntegerOptionItem.Create(RoleInfo, 12, OptionName.InsurerMaxVotes, new(1, 15, 1), 3, false)
            .SetValueFormat(OptionFormat.Votes);
        OptionAllowRepeat = BooleanOptionItem.Create(RoleInfo, 13, OptionName.InsurerAllowRepeat, false, false);
        OptionNotifyTarget = BooleanOptionItem.Create(RoleInfo, 14, OptionName.InsurerNotifyTarget, false, false);
        OptionNotifyAll = BooleanOptionItem.Create(RoleInfo, 15, OptionName.InsurerNotifyAll, true, false);
        OptionNeedTasks = BooleanOptionItem.Create(RoleInfo, 16, OptionName.InsurerNeedTasks, false, false);
        OptionTaskCount = IntegerOptionItem.Create(RoleInfo, 17, OptionName.InsurerTaskCount, new(1, 20, 1), 3, false, OptionNeedTasks)
            .SetValueFormat(OptionFormat.Pieces);
    }

    private int usesLeft;
    /// <summary>保険金で増えた票</summary>
    private int extraVotes;
    /// <summary>保険をかけている人</summary>
    private byte insured = byte.MaxValue;
    /// <summary>前の会議で保険をかけた人(続けてかけられない設定用)</summary>
    private byte lastInsured = byte.MaxValue;
    /// <summary>会議が終わって、保険が有効なターンに入ったか</summary>
    private bool active;
    /// <summary>有効なターン中に、保険をかけた人がキルされたか(その後に生き返っても変わらない)</summary>
    private bool insuredKilled;
    /// <summary>自投票して、次の投票で相手を選ぶ所か</summary>
    private bool selecting;
    private bool usedThisMeeting;

    private static string Title => Utils.ColorString(RoleInfo.RoleColor, $"【{GetString("Insurer")}】");
    private void Tell(PlayerControl to, string text) => Utils.SendMessageAutoSplit(text, true, Title, to.PlayerId);

    private bool CanInsure => Player.IsAlive() && !usedThisMeeting && usesLeft > 0
        && (!OptionNeedTasks.GetBool() || MyTaskState.HasCompletedEnoughCountOfTasks(OptionTaskCount.GetInt()));

    private void Cancel(string why)
    {
        if (insured == byte.MaxValue) return;
        Logger.Info($"{Player.GetNameWithRole()} : {Utils.GetPlayerById(insured)?.GetNameWithRole()} の保険が無効 ({why})", nameof(Insurer));
        insured = byte.MaxValue;
        active = false;
        insuredKilled = false;
    }

    /******** 会議: 自投票 → 投票した人に保険をかける ********/

    public override void OnStartMeeting()
    {
        selecting = false;
        usedThisMeeting = false;
        lastInsured = insured;
        if (insured == byte.MaxValue) return;
        if (!Player.IsAlive()) Cancel("保険屋が死亡");
        else if (!insuredKilled) Cancel("ターン中にキルされなかった");
        else Pay();
    }

    public override bool CheckVoteAsVoter(PlayerControl votedFor)
    {
        if (!CanInsure) return true;
        if (!selecting)
        {
            if (votedFor == null || votedFor.PlayerId != Player.PlayerId) return true;
            selecting = true;
            Tell(Player, GetString("InsurerSelecting"));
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
            Tell(Player, GetString("InsurerCanceled"));
            return false;
        }
        if (!votedFor.IsAlive()) return false;
        if (votedFor.PlayerId == lastInsured && !OptionAllowRepeat.GetBool())
        {
            Tell(Player, GetString("InsurerRepeat"));
            return false; // 選び直せる
        }

        selecting = false;
        usedThisMeeting = true;
        usesLeft--;
        insured = votedFor.PlayerId;
        active = false;
        insuredKilled = false;
        Logger.Info($"{Player.GetNameWithRole()} が {votedFor.GetNameWithRole()} に保険をかけた (残り {usesLeft} 回)", nameof(Insurer));
        Tell(Player, string.Format(GetString("InsurerInsured"), votedFor.GetRealName(true), usesLeft));
        if (OptionNotifyTarget.GetBool()) Tell(votedFor, GetString("InsurerNotice"));
        Utils.NotifyRoles(isForMeeting: true, NoCache: true);
        if (Player.AmOwner) HostMeetingNames.MoveMark(Mark, byte.MaxValue, insured);
        return false;
    }

    public override (byte? votedForId, int? numVotes, bool doVote) ModifyVote(byte voterId, byte sourceVotedForId, bool isIntentional)
    {
        var (votedForId, numVotes, doVote) = base.ModifyVote(voterId, sourceVotedForId, isIntentional);
        if (voterId == Player.PlayerId && extraVotes > 0) numVotes = 1 + extraVotes;
        return (votedForId, numVotes, doVote);
    }

    /******** ターン中 ********/

    public override void AfterMeetingTasks()
    {
        // 会議の後の処理は 2 回呼ばれるので、有効にするのは 1 回だけ
        if (!AmongUsClient.Instance.AmHost || active || insured == byte.MaxValue) return;
        var target = Utils.GetPlayerById(insured);
        // 会議中の死亡・追放と、この後すぐ死ぬ人(道連れ・後追い・呪いなど)は、ターン中のキルではない
        if (target == null || !target.IsAlive() || Main.AfterMeetingDeathPlayers.ContainsKey(insured)) Cancel("会議で死亡・追放");
        else if (!Player.IsAlive() || Main.AfterMeetingDeathPlayers.ContainsKey(Player.PlayerId)) Cancel("保険屋が死亡");
        else active = true;
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        // 死んだらすぐ無効にする(同じターンに生き返っても、保険は戻らない)
        if (AmongUsClient.Instance.AmHost && active && !Player.IsAlive()) Cancel("保険屋が死亡");
    }

    private void OnMurderPlayerOthers(MurderInfo info)
    {
        if (!AmongUsClient.Instance.AmHost || !active || info.IsMeeting) return;
        var (killer, target) = info.AttemptTuple;
        if (target == null || target.PlayerId != insured || !IsKilledByOther(killer, target)) return;
        insuredKilled = true;
        Logger.Info($"{Player.GetNameWithRole()} : 保険をかけた {target.GetNameWithRole()} がキルされた", nameof(Insurer));
    }

    private static bool IsKilledByOther(PlayerControl killer, PlayerControl target)
    {
        var state = PlayerState.GetByPlayerId(target.PlayerId);
        if (state.DeathReason is CustomDeathReason.Suicide or CustomDeathReason.FollowingSuicide or CustomDeathReason.Revenge
            or CustomDeathReason.Misfire or CustomDeathReason.Fall or CustomDeathReason.Vote or CustomDeathReason.Disconnected) return false;
        if (killer != null && killer.PlayerId != target.PlayerId) return true;
        // 爆発・ビームなどのキルは「自分で自分をキルした」形になるので、本当にキルした人を見る
        var real = state.RealKiller.Item2;
        return real != byte.MaxValue && real != target.PlayerId;
    }

    /******** 保険金 ********/

    /// <summary>全員への通知を出したフレーム(保険屋が何人いても、1 会議に 1 回だけ)</summary>
    private static int notifiedFrame = -1;

    private void Pay()
    {
        insured = byte.MaxValue;
        active = false;
        insuredKilled = false;
        extraVotes = Mathf.Min(extraVotes + OptionVotesPerPay.GetInt(), OptionMaxVotes.GetInt());
        Logger.Info($"{Player.GetNameWithRole()} : 保険金が支払われた (増えた票 {extraVotes})", nameof(Insurer));

        var notifyAll = OptionNotifyAll.GetBool() && notifiedFrame != Time.frameCount;
        if (notifyAll) notifiedFrame = Time.frameCount;
        _ = new LateTask(() =>
        {
            if (!GameStates.IsMeeting) return;
            if (notifyAll) Utils.SendMessageAutoSplit(GetString("InsurerPaidAll"), true, Title);
            if (Player != null && Player.IsAlive()) Tell(Player, string.Format(GetString("InsurerPaid"), extraVotes + 1));
        }, 5f, "Insurer.Paid");
    }

    /******** 表示 ********/

    private static string Mark => Utils.ColorString(RoleInfo.RoleColor, "保");

    /// <summary>自分からは、保険をかけている人に印が見える</summary>
    public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        return Is(seer) && seen.PlayerId == insured ? Mark : "";
    }
    public override string GetSuffix(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (!isForMeeting || !Is(seer) || !Is(seen) || !CanInsure) return "";
        return GetString("InsurerVote").Color(RoleInfo.RoleColor);
    }
    /// <summary>残りの回数と、増えた票</summary>
    public override string GetProgressText(bool comms = false)
        => Utils.ColorString(usesLeft > 0 ? RoleInfo.RoleColor : Color.gray, $"({usesLeft})")
            + (extraVotes > 0 ? Utils.ColorString(RoleInfo.RoleColor, $"+{extraVotes}票") : "");
}
