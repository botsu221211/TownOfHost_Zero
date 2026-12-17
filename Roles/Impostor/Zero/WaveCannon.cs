using AmongUs.GameOptions;

using TownOfHostY.Modules;
using TownOfHostY.Roles.Core;
using TownOfHostY.Roles.Core.Interfaces;

namespace TownOfHostY.Roles.Impostor;

/// <summary>
/// 波動砲 / WaveCannon (TOH_Zero・SuperNewRoles から移植。見せ方は TownOfHost-Pko を参考)
/// ・ファントムのボタンで波動砲を撃つ。チャージの間はその場から動けない
/// ・チャージが終わると、向いている方向にビームが出る。ビームの線の上にいる人は死ぬ(インポスターには当たらない)
/// ・会議・死亡・はしごでキャンセル
/// </summary>
public sealed class WaveCannon : RoleBase, IImpostor
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(WaveCannon),
            player => new WaveCannon(player),
            CustomRoles.WaveCannon,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            (int)Options.offsetId.ImpY + 2800,
            SetupOptionItem,
            "波動砲"
        );
    public WaveCannon(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        beam = new WaveCannonBeam(player,
            () => OptionChargeTime.GetFloat(),
            () => WaveCannonBeamTime,
            target => BrawlMode.InGame || target.GetCustomRole().GetCustomRoleTypes() != CustomRoleTypes.Impostor, // 大乱闘では誰にでも当たる
            OnBeamFinished);
    }

    private static OptionItem OptionKillCooldown;
    private static OptionItem OptionCooldown;
    private static OptionItem OptionChargeTime;
    private static OptionItem OptionSyncKillCooldown;
    enum OptionName
    {
        WaveCannonCooldown,
        WaveCannonChargeTime,
        WaveCannonSyncKillCooldown,
    }
    /// <summary>ビームが出ている時間(秒)</summary>
    public const float WaveCannonBeamTime = 1.5f;

    private readonly WaveCannonBeam beam;

    private static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(2.5f, 180f, 2.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 11, OptionName.WaveCannonCooldown, new(2.5f, 180f, 2.5f), 20f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionChargeTime = FloatOptionItem.Create(RoleInfo, 12, OptionName.WaveCannonChargeTime, new(0.5f, 15f, 0.5f), 3f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSyncKillCooldown = BooleanOptionItem.Create(RoleInfo, 13, OptionName.WaveCannonSyncKillCooldown, true, false);
    }

    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = OptionCooldown.GetFloat();

    public override bool OnCheckVanish(ref float killCooldown, ref bool canResetAbilityCooldown)
    {
        killCooldown = -1f; // キルクールは変えない
        if (!AmongUsClient.Instance.AmHost) return false;
        if (!beam.Start())
        {
            canResetAbilityCooldown = false;
            return false;
        }
        canResetAbilityCooldown = true;
        return false; // 透明にはならない
    }

    private void OnBeamFinished(bool hit)
    {
        if (Player == null || !Player.IsAlive()) return;
        Player.RpcResetAbilityCooldown();
        // 撃った後にキルクールも同じだけリセットする(設定)
        if (OptionSyncKillCooldown.GetBool()) Player.SetKillCooldown();
    }

    public override void OnFixedUpdate(PlayerControl player) => beam.Update();
    public override void OnStartMeeting() => beam.Cancel();
    public override void OnMurderPlayerAsTarget(MurderInfo info) => beam.Cancel();
    public override void OnDestroy() => beam.Dispose();

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        if (isForMeeting || seer == null || seer.PlayerId != Player.PlayerId || (seen != null && seen.PlayerId != Player.PlayerId)) return "";
        return beam.IsActive ? beam.GetLowerText("") : "";
    }
    public override string GetAbilityButtonText() => "波動砲";
}
