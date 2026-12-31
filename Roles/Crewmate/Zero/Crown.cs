using AmongUs.GameOptions;

using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Crewmate;

public sealed class Crown : RoleBase, IAwakeningRole, IKiller, ISchrodingerCatOwner
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Crown),
            player => new Crown(player),
            CustomRoles.Crown,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            (int)Options.offsetId.CrewY + 2902,
            SetupOptionItem,
            "クラウン",
            "#FFFBE3"
        );

    public Crown(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        awakened = false;
        hasTasks = () => awakened ? HasTask.False : HasTask.True;
    }

    private bool awakened;

    public bool IsAwakened => awakened;

    public static bool HidesSubRolesFrom(PlayerControl seer, PlayerControl seen)
        => seer != seen && seen.GetRoleClass() is Crown crown && crown.awakened;

    public bool CanKill => awakened;

    // シュレディンガーの猫を切ったらクルー陣営の猫になる(シェリフと同じ)
    public Neutral.SchrodingerCat.TeamType SchrodingerCatChangeTo => Neutral.SchrodingerCat.TeamType.Crew;

    public bool CanUseSabotageButton() => false;

    public bool CanUseImpostorVentButton() => awakened && OptionVentOnAwaken.GetBool();

    public bool CanUseKillButton() => awakened && Player.IsAlive();

    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (!awakened || info.IsSuicide || !info.CanKill) return;
        (var killer, var target) = info.AttemptTuple;
        if (killer == null || target == null) return;

        if (target.Is(CustomRoles.Lovers) && !OptionCanKillLovers.GetBool())
        {
            info.DoKill = false;
            return;
        }

        if (target.GetCustomRole().IsCrewmate())
        {
            PlayerState.GetByPlayerId(killer.PlayerId).DeathReason = CustomDeathReason.Misfire;
            killer.RpcMurderPlayer(killer);
            info.DoKill = false;
            return;
        }

        bool allowed = target.GetCustomRole().GetCustomRoleTypes() switch
        {
            CustomRoleTypes.Madmate => OptionCanKillMadmate.GetBool(),
            CustomRoleTypes.Neutral => OptionCanKillNeutral.GetBool(),
            _ => true,
        };

        if (!allowed)
        {
            info.DoKill = false;
            return;
        }
        killer.ResetKillCooldown();
    }

    private bool followingDeathSent;

    // 自分以外のクルー陣営が全員いなくなったら後追いする
    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !awakened || followingDeathSent || !Player.IsAlive()) return;
        foreach (var pc in PlayerControl.AllPlayerControls)
        {
            if (pc == null || pc.PlayerId == Player.PlayerId || !pc.IsAlive()) continue;
            if (pc.GetCustomRole().IsCrewmate()) return;
        }
        followingDeathSent = true;
        PlayerState.GetByPlayerId(Player.PlayerId).DeathReason = CustomDeathReason.FollowingSuicide;
        Player.RpcMurderPlayer(Player);
    }

    private static OptionItem OptionAwakenAliveCount;
    private static OptionItem OptionVentOnAwaken;
    private static OptionItem OptionBuffOnAwaken;
    private static OptionItem OptionGrantLighting;
    private static OptionItem OptionGrantTiebreaker;
    private static OptionItem OptionGrantSeeing;
    private static OptionItem OptionKillCooldown;
    private static OptionItem OptionCanKillMadmate;
    private static OptionItem OptionCanKillNeutral;
    private static OptionItem OptionCanKillLovers;

    enum OptionName
    {
        CrownAwakenAliveCount,
        CrownVentOnAwaken,
        CrownBuffOnAwaken,
        CrownGrantLighting,
        CrownGrantTiebreaker,
        CrownGrantSeeing,
        CrownCanKillMadmate,
        CrownCanKillNeutral,
        CrownCanKillLovers,
    }

    private static void SetupOptionItem()
    {
        OptionAwakenAliveCount = IntegerOptionItem.Create(RoleInfo, 10, OptionName.CrownAwakenAliveCount, new(1, 15, 1), 3, false)
            .SetValueFormat(OptionFormat.Players);
        OptionVentOnAwaken = BooleanOptionItem.Create(RoleInfo, 11, OptionName.CrownVentOnAwaken, true, false);
        OptionBuffOnAwaken = BooleanOptionItem.Create(RoleInfo, 12, OptionName.CrownBuffOnAwaken, true, false);
        OptionGrantLighting = BooleanOptionItem.Create(RoleInfo, 13, OptionName.CrownGrantLighting, true, false, OptionBuffOnAwaken);
        OptionGrantTiebreaker = BooleanOptionItem.Create(RoleInfo, 14, OptionName.CrownGrantTiebreaker, true, false, OptionBuffOnAwaken);
        OptionGrantSeeing = BooleanOptionItem.Create(RoleInfo, 15, OptionName.CrownGrantSeeing, false, false, OptionBuffOnAwaken);
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 17, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 20f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCanKillMadmate = BooleanOptionItem.Create(RoleInfo, 18, OptionName.CrownCanKillMadmate, true, false);
        OptionCanKillNeutral = BooleanOptionItem.Create(RoleInfo, 19, OptionName.CrownCanKillNeutral, true, false);
        OptionCanKillLovers = BooleanOptionItem.Create(RoleInfo, 20, OptionName.CrownCanKillLovers, true, false);
    }

    public static bool IsAwakenCondition(int aliveCrewExcludingCrown, int nonCrewCount, int crewCount)
        => aliveCrewExcludingCrown <= OptionAwakenAliveCount.GetInt()
        && nonCrewCount <= crewCount;

    public override bool OnCompleteTask()
    {
        TryAwaken();
        if (GameStates.IsInTask) SetKillerView(true);
        return true;
    }

    public override void AfterMeetingTasks()
    {
        TryAwaken();
        if (!AmongUsClient.Instance.AmHost || !awakened) return;
        // 会議の後の処理は 2 回呼ばれる。暗転対策の役職の戻しが終わってからキルボタンを出す(ゴールドスターと同じ)
        _ = new LateTask(() =>
        {
            if (Player == null || !GameStates.IsInTask || MeetingHud.Instance != null || ExileController.Instance != null) return;
            SetKillerView(true);
        }, 1.5f, "Crown.AfterMeeting");
    }

    // 会議の間は本人の画面もクルーに戻す(インポスターのままだと暗転対策とぶつかる)。会議の後にまた出す
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target) => SetKillerView(false);
    public override void OnStartMeeting() => SetKillerView(false);

    // 死んだら幽霊のクルーにする
    public override void OnMurderPlayerAsTarget(MurderInfo info)
    {
        if (!AmongUsClient.Instance.AmHost || !killerView) return;
        _ = new LateTask(() =>
        {
            if (Player != null && !Player.IsAlive()) SetKillerView(false);
        }, 0.5f, "Crown.DeadReset");
    }

    /// <summary>生き返った後に呼ぶ (Modules.Revive)。覚醒していれば、キルボタンをもう一度出す</summary>
    public void OnRevived() => _ = new LateTask(() =>
    {
        // 本人の画面の役職が戻り終わってから。会議になっていたら、会議の後の処理に任せる
        if (Player == null || !GameStates.IsInTask || MeetingHud.Instance != null || ExileController.Instance != null) return;
        SetKillerView(true);
    }, 2.5f, "Crown.Revived");

    /// <summary>本人の画面でインポスターになっているか</summary>
    private bool killerView;

    /// <summary>キルできる状態か(本人の画面でインポスターになっている)</summary>
    public static bool IsKillerNow(PlayerControl pc)
        => pc != null && pc.GetRoleClass() is Crown crown && crown.killerView && pc.IsAlive();

    /// <summary>本人の画面でだけインポスターにして、キルボタンを出す/消す。ホストはキルボタンを MOD が出すので役職は変えない</summary>
    private void SetKillerView(bool on)
    {
        if (!AmongUsClient.Instance.AmHost || killerView == on) return;
        if (on && (!awakened || !Player.IsAlive())) return;
        killerView = on;

        var clientId = Player.GetClientId();
        if (clientId != -1 && !Player.AmOwner)
        {
            if (on)
            {
                // 本物のインポスター側は本人の画面でクルーに見せる
                foreach (var target in Main.AllAlivePlayerControls)
                {
                    if (target.PlayerId == Player.PlayerId || !GuardDog.IsRealImpostorSide(target)) continue;
                    target.RpcSetRoleDesync(RoleTypes.Crewmate, clientId);
                }
                Player.RpcSetRoleDesync(RoleTypes.Impostor, clientId);
            }
            else Player.RpcSetRoleDesync(Player.IsAlive() ? RoleTypes.Crewmate : RoleTypes.CrewmateGhost, clientId);
        }
        Player.ResetKillCooldown();
        Player.MarkDirtySettings();
        if (on)
            _ = new LateTask(() =>
            {
                if (killerView && Player != null && Player.IsAlive() && GameStates.IsInTask) Player.SetKillCooldown();
            }, 0.3f, "Crown.KillCooldown");
    }

    private void TryAwaken()
    {
        if (!AmongUsClient.Instance.AmHost || awakened || !Player.IsAlive()) return;
        if (MyTaskState.CompletedTasksCount < MyTaskState.AllTasksCount) return;

        int aliveCrewExcludingCrown = 0, nonCrewCount = 0, crewCount = 0;
        foreach (var pc in PlayerControl.AllPlayerControls)
        {
            if (pc == null || !pc.IsAlive()) continue;
            if (pc.GetCustomRole().IsCrewmate())
            {
                crewCount++;
                if (pc.PlayerId != Player.PlayerId) aliveCrewExcludingCrown++;
            }
            else nonCrewCount++;
        }
        if (!IsAwakenCondition(aliveCrewExcludingCrown, nonCrewCount, crewCount)) return;

        Awaken();
    }

    public override void ApplyGameOptions(IGameOptions opt)
    {
        if (!awakened) return;
        opt.SetVision(false);
    }

    public override bool OnEnterVent(PlayerPhysics physics, int ventId)
        => awakened && OptionVentOnAwaken.GetBool();

    private void Awaken()
    {
        awakened = true;
        Logger.Info($"{Player.GetNameWithRole()} : 覚醒", nameof(Crown));

        var state = PlayerState.GetByPlayerId(Player.PlayerId);
        foreach (var sub in Player.GetCustomSubRoles().ToArray()) // 中で外すので写しを回す
        {
            if (!sub.IsDebuffAddOn()) continue;
            state.RemoveSubRole(sub);
            Thief.RemoveFromAddOnList(sub, Player.PlayerId); // 持ち主の一覧からも外さないと効果が残る
        }

        GameData.Instance.RecomputeTaskCounts();

        Player.MarkDirtySettings();

        if (OptionBuffOnAwaken.GetBool())
        {
            if (OptionGrantLighting.GetBool()) Player.RpcSetCustomRole(CustomRoles.AddLight);
            if (OptionGrantTiebreaker.GetBool()) Player.RpcSetCustomRole(CustomRoles.TieBreaker);
            if (OptionGrantSeeing.GetBool()) Player.RpcSetCustomRole(CustomRoles.AddSeer);
        }

        Utils.SendMessageAutoSplit("覚醒した！ あなたは「クラウン」です。\nキルボタンで敵を倒せるようになりました。\nクルー陣営をキルしようとすると、自分が死亡します。",
            true, Utils.ColorString(RoleInfo.RoleColor, "【クラウン】"), Player.PlayerId);
        // 覚醒したことが周りに知られると不利なので、光と文字は本人の画面にだけ出す
        _ = new LateTask(() =>
        {
            if (Player == null || !Player.IsAlive() || !GameStates.IsInTask || ExileController.Instance != null) return;
            glowUntil = UnityEngine.Time.time + 5f;
            Player.KillFlash();
            Utils.NotifyRoles(SpecifySeer: Player);
            _ = new LateTask(() => { if (Player != null && GameStates.IsInGame) Utils.NotifyRoles(SpecifySeer: Player); }, 5.1f, "Crown.GlowEnd");
        }, 2f, "Crown.Glow");
        Utils.NotifyRoles();
    }

    private float glowUntil = -1f;
    public override string GetSuffix(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        return !isForMeeting && seer == seen && UnityEngine.Time.time < glowUntil ? Utils.ColorString(RoleInfo.RoleColor, "★ 覚醒 ★") : "";
    }
}
