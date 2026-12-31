using System.Linq;
using AmongUs.GameOptions;

using TownOfHostZero.Modules;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Madmate;

/// <summary>
/// マッドレーザー / MadLaser (TOH_Zero)
/// 「レーザーで最後の悪あがきをせよ」
/// ・インポスターが全滅すると、レーザー(波動砲)が解禁されるマッドメイト。普通のキルはできない
/// ・解禁されると本人の画面でファントムになり、ファントムのボタンでレーザーを撃つ(チャージ → ビーム。波動砲と同じ)
/// ・インポスターが全滅しても、レーザーが残っている間はクルーの勝ちにならない
///   レーザーを撃ち切るか死ぬとクルーの勝ち。レーザーでクルーを全滅させればインポスター陣営の勝ち
/// </summary>
public sealed class MadLaser : RoleBase, IKiller
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(MadLaser),
            player => new MadLaser(player),
            CustomRoles.MadLaser,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Madmate,
            (int)Options.offsetId.MadY + 1200, // マッドの一番下に出す
            SetupOptionItem,
            "マッドレーザー"
        );
    public MadLaser(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.False
    )
    {
        usesLeft = OptionUses.GetInt();
        unlocked = false;
        beam = new WaveCannonBeam(player,
            () => OptionChargeTime.GetFloat(),
            () => Impostor.WaveCannon.WaveCannonBeamTime,
            target => !target.GetCustomRole().IsImpostorTeam(),
            OnBeamFinished,
            "#ff1744",
            "レーザー");
    }

    private static OptionItem OptionCooldown;
    private static OptionItem OptionUses;
    private static OptionItem OptionChargeTime;
    enum OptionName
    {
        MadLaserCooldown,
        MadLaserUses,
        WaveCannonChargeTime,
    }

    private readonly WaveCannonBeam beam;
    private int usesLeft;
    /// <summary>インポスターが全滅して、レーザーが解禁された</summary>
    private bool unlocked;
    private static readonly string Title = Utils.ColorString(Utils.GetRoleColor(CustomRoles.MadLaser), "【マッドレーザー】");

    private static void SetupOptionItem()
    {
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 10, OptionName.MadLaserCooldown, new(0.5f, 100f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionUses = IntegerOptionItem.Create(RoleInfo, 11, OptionName.MadLaserUses, new(1, 15, 1), 1, false)
            .SetValueFormat(OptionFormat.Times);
        OptionChargeTime = FloatOptionItem.Create(RoleInfo, 12, OptionName.WaveCannonChargeTime, new(0.5f, 15f, 0.5f), 3f, false)
            .SetValueFormat(OptionFormat.Seconds);
        Options.SetUpAddOnOptions(RoleInfo.ConfigId + 20, RoleInfo.RoleName, RoleInfo.Tab);
    }

    // ───── 普通のキルはできない ─────
    public bool CanKill => false;
    public bool CanUseKillButton() => false;
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => false;
    public float CalculateKillCooldown() => 999f;
    public void OnCheckMurderAsKiller(MurderInfo info) => info.DoKill = false;
    public override bool OnInvokeSabotage(SystemTypes systemType) => false;

    public override void ApplyGameOptions(IGameOptions opt)
    {
        // 本人の画面でファントムになっても、視界はクルーのまま
        opt.SetVision(false);
        AURoleOptions.PhantomCooldown = OptionCooldown.GetFloat();
    }

    // ───── 解禁(インポスターの全滅) ─────
    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        beam.Update();
        if (unlocked || !Player.IsAlive() || !GameStates.IsInTask || GameStates.IsMeeting || MeetingHud.Instance != null || ExileController.Instance != null) return;
        if (Utils.AlivePlayersCount(CountTypes.Impostor) > 0) return;
        Unlock();
    }
    private void Unlock()
    {
        unlocked = true;
        Logger.Info($"{Player.GetNameWithRole()} : インポスターが全滅したので、レーザーが解禁された", nameof(MadLaser));
        // 本人の画面でだけファントムにする(ほかの人の画面ではクルーのまま)
        if (Player.AmOwner) Player.StartCoroutine(Player.CoSetRole(RoleTypes.Phantom, true));
        else
        {
            var clientId = Player.GetClientId();
            if (clientId != -1) Player.RpcSetRoleDesync(RoleTypes.Phantom, clientId);
        }
        Player.MarkDirtySettings();
        _ = new LateTask(() =>
        {
            if (Player != null && Player.IsAlive() && GameStates.IsInTask) Player.RpcResetAbilityCooldown();
        }, 0.5f, "MadLaser.Unlock");
        Utils.SendMessageAutoSplit($"インポスターが全滅しました…\nレーザーが解禁されました！ファントムのボタンで撃てます(残り{usesLeft}回)。\nレーザーが残っている間は、クルーは勝てません。", true, Title, Player.PlayerId);
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    // ───── レーザー(ファントムのボタン) ─────
    public override bool OnCheckVanish(ref float killCooldown, ref bool canResetAbilityCooldown)
    {
        killCooldown = -1f;
        if (!AmongUsClient.Instance.AmHost) return false;
        if (!unlocked || usesLeft <= 0) return false;
        canResetAbilityCooldown = beam.Start();
        return false; // 透明にはならない
    }
    private void OnBeamFinished(bool hit)
    {
        // 撃ち終わった時に 1 回減らす(会議などでキャンセルされた時は減らない)
        usesLeft--;
        Logger.Info($"{Player.GetNameWithRole()} : レーザーの残り {usesLeft} 回", nameof(MadLaser));
        if (Player != null && Player.IsAlive() && usesLeft > 0) Player.RpcResetAbilityCooldown();
        Utils.NotifyRoles(SpecifySeer: Player);
    }
    public override bool CanUseAbilityButton() => Player.IsAlive() && unlocked && usesLeft > 0;

    public override void OnStartMeeting() => beam.Cancel();
    public override void OnDestroy() => beam.Dispose();
    public override void OnMurderPlayerAsTarget(MurderInfo info)
    {
        beam.Cancel();
        ResetGhostRole();
    }
    public override void OnExileWrapUp(NetworkedPlayerInfo exiled, ref bool DecidedWinner)
    {
        if (exiled != null && exiled.PlayerId == Player.PlayerId) ResetGhostRole();
    }
    /// <summary>ファントムのまま死んだら、本人の画面で幽霊のクルーにする(幽霊のインポスターにしない)</summary>
    private void ResetGhostRole()
    {
        if (!AmongUsClient.Instance.AmHost || !unlocked || Player.AmOwner) return;
        _ = new LateTask(() =>
        {
            if (Player == null || Player.IsAlive()) return;
            var clientId = Player.GetClientId();
            if (clientId != -1) Player.RpcSetRoleDesync(RoleTypes.CrewmateGhost, clientId);
        }, 0.5f, "MadLaser.Ghost");
    }

    /// <summary>レーザーが残っているマッドレーザーがいるか(生きていて、残り回数があるか撃っている途中)</summary>
    public static bool AnyArmed()
        => Main.AllAlivePlayerControls.Any(pc => pc.GetRoleClass() is MadLaser m && (m.usesLeft > 0 || m.beam.IsActive));

    public override string GetProgressText(bool comms = false)
        => Utils.ColorString(unlocked && usesLeft > 0 ? RoleInfo.RoleColor : UnityEngine.Color.gray, $"({usesLeft})");
    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        if (isForMeeting || seer == null || seer.PlayerId != Player.PlayerId || (seen != null && seen.PlayerId != Player.PlayerId)) return "";
        if (beam.IsActive) return beam.GetLowerText("");
        return unlocked ? "" : Utils.ColorString(UnityEngine.Color.gray, "インポスターが全滅するとレーザーが解禁");
    }
    public override string GetAbilityButtonText() => "レーザー";
}
