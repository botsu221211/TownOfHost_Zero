using AmongUs.GameOptions;

using TownOfHostZero.Modules;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Neutral;

/// <summary>
/// 波動砲ジャッカル / WaveCannonJackal (TOH_Zero・SuperNewRoles から移植。見せ方は TownOfHost-Pko を参考)
/// ジャッカル陣営。普通のキルに加えて、ファントムのボタンで波動砲を撃てる
/// ・チャージの間はその場から動けない。チャージが終わると向いている方向にビーム(ジャッカル陣営には当たらない)
/// ・設定でサイドキックを 1 人作れる(ペットでキルモード ⇔ サイドキックモード。ジャッカルと同じ)
/// ・死ぬとサイドキックがジャッカルに昇格する
/// </summary>
public sealed class WaveCannonJackal : RoleBase, IKiller, ISchrodingerCatOwner
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(WaveCannonJackal),
            player => new WaveCannonJackal(player),
            CustomRoles.WaveCannonJackal,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Neutral,
            (int)Options.offsetId.NeuJackal + 300,
            SetupOptionItem,
            "波動砲ジャッカル",
            "#00b4eb",
            true,
            countType: CountTypes.Jackal
        );
    public WaveCannonJackal(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.False
    )
    {
        canSidekickCount = OptionCanCreateSidekick.GetBool() ? 1 : 0;
        sidekickMode = false;
        beam = new WaveCannonBeam(player,
            () => OptionChargeTime.GetFloat(),
            () => Impostor.WaveCannon.WaveCannonBeamTime,
            target => target.GetCustomRole().GetRoleInfo()?.CountType != CountTypes.Jackal,
            OnBeamFinished);
    }

    private static OptionItem OptionKillCooldown;
    private static OptionItem OptionCanVent;
    private static OptionItem OptionHasImpostorVision;
    private static OptionItem OptionCanCreateSidekick;
    private static OptionItem OptionCooldown;
    private static OptionItem OptionChargeTime;
    private static OptionItem OptionSyncKillCooldown;
    enum OptionName
    {
        JackalCanCreateSidekick,
        WaveCannonCooldown,
        WaveCannonChargeTime,
        WaveCannonSyncKillCooldown,
    }

    private readonly WaveCannonBeam beam;
    private int canSidekickCount;
    /// <summary>サイドキックモードか(false = キルモード)。ペットで切り替える</summary>
    private bool sidekickMode;

    public SchrodingerCat.TeamType SchrodingerCatChangeTo => SchrodingerCat.TeamType.Jackal;
    public static CustomRoles[] AdditionalRoles => OptionCanCreateSidekick?.GetBool() == true ? [CustomRoles.JSidekick] : [];

    private static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(2.5f, 180f, 2.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCanVent = BooleanOptionItem.Create(RoleInfo, 11, GeneralOption.CanVent, true, false);
        OptionHasImpostorVision = BooleanOptionItem.Create(RoleInfo, 12, GeneralOption.ImpostorVision, true, false);
        OptionCanCreateSidekick = BooleanOptionItem.Create(RoleInfo, 13, OptionName.JackalCanCreateSidekick, true, false);
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 14, OptionName.WaveCannonCooldown, new(2.5f, 180f, 2.5f), 20f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionChargeTime = FloatOptionItem.Create(RoleInfo, 15, OptionName.WaveCannonChargeTime, new(0.5f, 15f, 0.5f), 3f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSyncKillCooldown = BooleanOptionItem.Create(RoleInfo, 16, OptionName.WaveCannonSyncKillCooldown, true, false);
    }

    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => OptionCanVent.GetBool();
    public override bool OnInvokeSabotage(SystemTypes systemType) => false;
    public override void ApplyGameOptions(IGameOptions opt)
    {
        opt.SetVision(OptionHasImpostorVision.GetBool());
        AURoleOptions.PhantomCooldown = OptionCooldown.GetFloat();
    }
    public void ApplySchrodingerCatOptions(IGameOptions option) => option.SetVision(OptionHasImpostorVision.GetBool());

    // ───── 波動砲(ファントムのボタン) ─────
    public override bool OnCheckVanish(ref float killCooldown, ref bool canResetAbilityCooldown)
    {
        killCooldown = -1f; // キルクールは変えない
        if (!AmongUsClient.Instance.AmHost) return false;
        canResetAbilityCooldown = beam.Start();
        return false; // 透明にはならない
    }
    private void OnBeamFinished(bool hit)
    {
        if (Player == null || !Player.IsAlive()) return;
        Player.RpcResetAbilityCooldown();
        if (OptionSyncKillCooldown.GetBool()) Player.SetKillCooldown();
    }
    public override void OnFixedUpdate(PlayerControl player) => beam.Update();
    public override void OnStartMeeting() => beam.Cancel();
    public override void OnDestroy() => beam.Dispose();

    // ───── ペット: キルモード ⇔ サイドキックモード(ジャッカルと同じ) ─────
    public override bool UsePetAbility => Player.IsAlive() && canSidekickCount > 0;
    public override float PetCooldown => 1f;
    public override void OnPet()
    {
        if (!AmongUsClient.Instance.AmHost || canSidekickCount <= 0) return;
        sidekickMode = !sidekickMode;
        Logger.Info($"{Player.GetNameWithRole()} : {(sidekickMode ? "サイドキックモード" : "キルモード")}", nameof(WaveCannonJackal));
        Utils.NotifyRoles(SpecifySeer: Player);
    }
    public bool OverrideKillButtonText(out string text)
    {
        text = "サイドキック";
        return sidekickMode && canSidekickCount > 0;
    }
    public override string GetProgressText(bool comms = false)
        => canSidekickCount > 0
            ? Utils.ColorString(RoleInfo.RoleColor, sidekickMode ? "(サイドキック)" : "(キル)")
            : "";

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        (var killer, var target) = info.AttemptTuple;
        if (info.IsSuicide) return;
        // 仲間のサイドキックはキルできない
        if (target != null && target.Is(CustomRoles.JSidekick))
        {
            info.DoKill = false;
            return;
        }
        if (canSidekickCount <= 0 || !sidekickMode) return;

        if (target != null && JackalTeamSync.IsJackalCamp(target))
        {
            info.DoKill = false;
            Logger.Info($"cantSidekickJackalCamp: {Player.GetNameWithRole()} : {target.GetNameWithRole()}", nameof(WaveCannonJackal));
            return;
        }

        // サイドキックモード: キルせずにサイドキックにする(作ったらキルモードに戻る)
        info.DoKill = false;
        canSidekickCount--;
        sidekickMode = false;
        Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} をサイドキックにする", nameof(WaveCannonJackal));
        Jackal.MakeSidekick(killer, target);
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    // ───── 死んだらサイドキックが昇格 ─────
    public override void OnMurderPlayerAsTarget(MurderInfo info)
    {
        beam.Cancel();
        if (!AmongUsClient.Instance.AmHost || Player.PlayerId != info.AttemptTarget.PlayerId) return;
        _ = new LateTask(Jackal.CheckPromoted, 0.5f, "WaveCannonJackalPromotedByKill");
    }
    public override void OnExileWrapUp(NetworkedPlayerInfo exiled, ref bool DecidedWinner)
    {
        if (!AmongUsClient.Instance.AmHost || exiled == null || Player.PlayerId != exiled.PlayerId) return;
        _ = new LateTask(Jackal.CheckPromoted, 0.5f, "WaveCannonJackalPromotedByExiled");
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        if (isForMeeting || seer == null || seer.PlayerId != Player.PlayerId || (seen != null && seen.PlayerId != Player.PlayerId)) return "";
        return beam.IsActive ? beam.GetLowerText("") : "";
    }
    public override string GetAbilityButtonText() => "波動砲";
}
