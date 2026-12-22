using AmongUs.GameOptions;

using TownOfHostY.Roles.Core;
using TownOfHostY.Roles.Core.Interfaces;

namespace TownOfHostY.Roles.Crewmate;

public sealed class Crown : RoleBase, IAwakeningRole, IKiller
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
        followingCheck = _ => CheckFollowingDeath();
        hasTasks = () => awakened ? HasTask.False : HasTask.True;
    }

    private bool awakened;
    private readonly System.Action<PlayerControl> followingCheck;

    public bool IsAwakened => awakened;

    public static bool HidesSubRolesFrom(PlayerControl seer, PlayerControl seen)
        => seer != seen && seen.GetRoleClass() is Crown crown && crown.awakened;

    public bool CanKill => awakened;

    public bool CanUseSabotageButton() => false;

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

        bool allowed = target.GetCustomRoleTypes() switch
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

    private void CheckFollowingDeath()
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
        OptionAwakenAliveCount = IntegerOptionItem.Create(RoleInfo, 10, OptionName.CrownAwakenAliveCount, new(1, 15, 1), 3, false);
        OptionVentOnAwaken = BooleanOptionItem.Create(RoleInfo, 11, OptionName.CrownVentOnAwaken, true, false);
        OptionBuffOnAwaken = BooleanOptionItem.Create(RoleInfo, 12, OptionName.CrownBuffOnAwaken, true, false);
        OptionGrantLighting = BooleanOptionItem.Create(RoleInfo, 13, OptionName.CrownGrantLighting, true, false, OptionBuffOnAwaken);
        OptionGrantTiebreaker = BooleanOptionItem.Create(RoleInfo, 14, OptionName.CrownGrantTiebreaker, true, false, OptionBuffOnAwaken);
        OptionGrantSeeing = BooleanOptionItem.Create(RoleInfo, 15, OptionName.CrownGrantSeeing, false, false, OptionBuffOnAwaken);
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 17, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 20f, false);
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
        return true;
    }

    public override void AfterMeetingTasks() => TryAwaken();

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

    public override void OnDestroy()
    {
        CustomRoleManager.OnFixedUpdateOthers.Remove(followingCheck);
        base.OnDestroy();
    }

    private void Awaken()
    {
        awakened = true;
        Logger.Info($"{Player.GetNameWithRole()} : 覚醒", nameof(Crown));

        var state = PlayerState.GetByPlayerId(Player.PlayerId);
        foreach (var sub in Player.GetCustomSubRoles())
        {
            if (sub.IsDebuffAddOn()) state.RemoveSubRole(sub);
        }

        CustomRoleManager.OnFixedUpdateOthers.Add(followingCheck);

        GameData.Instance.RecomputeTaskCounts();

        var clientId = Player.GetClientId();
        foreach (var target in Main.AllAlivePlayerControls)
        {
            if (target.PlayerId == Player.PlayerId) continue;
            if (target.GetCustomRole().GetRoleInfo()?.IsDesyncImpostor == true) continue;
            if (target.GetCustomRole().GetRoleTypes() is RoleTypes.Impostor or RoleTypes.Shapeshifter or RoleTypes.Phantom or RoleTypes.Viper)
                target.RpcSetRoleDesync(RoleTypes.Crewmate, clientId);
        }
        Player.RpcSetRoleDesync(RoleTypes.Impostor, clientId);
        Player.MarkDirtySettings();

        if (OptionBuffOnAwaken.GetBool())
        {
            if (OptionGrantLighting.GetBool()) Player.RpcSetCustomRole(CustomRoles.AddLight);
            if (OptionGrantTiebreaker.GetBool()) Player.RpcSetCustomRole(CustomRoles.TieBreaker);
            if (OptionGrantSeeing.GetBool()) Player.RpcSetCustomRole(CustomRoles.AddSeer);
        }

        Utils.NotifyRoles();
    }
}
