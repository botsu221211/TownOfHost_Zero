using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Roles.Crewmate;

/// <summary>
/// ダイナマイト / Dynamiter (エンジニア置き換えのクルー)
/// 「派手に散るのが私の美学よ！」
/// ・ベントに入ろうとすると (入らずに) 大爆発して、範囲の中のプレイヤーを巻き込んでキルする
/// ・設定で自分も死ぬ (オフなら生き残り、クールごとに何度でも爆発できる)
/// </summary>
public sealed class Dynamiter : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Dynamiter),
            player => new Dynamiter(player),
            CustomRoles.Dynamiter,
            () => RoleTypes.Engineer,
            CustomRoleTypes.Crewmate,
            (int)Options.offsetId.CrewY + 3200,
            SetupOptionItem,
            "ダイナマイト",
            "#e8562a"
        );
    public Dynamiter(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
    }

    private static OptionItem OptionCooldown, OptionRadius, OptionSuicide;
    enum OptionName
    {
        DynamiterCooldown,
        DynamiterRadius,
        DynamiterSuicide,
    }
    private static void SetupOptionItem()
    {
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 10, OptionName.DynamiterCooldown, new(10f, 60f, 5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionRadius = FloatOptionItem.Create(RoleInfo, 11, OptionName.DynamiterRadius, new(0.5f, 3f, 0.5f), 1.5f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionSuicide = BooleanOptionItem.Create(RoleInfo, 12, OptionName.DynamiterSuicide, true, false);
    }

    public override void ApplyGameOptions(IGameOptions opt)
    {
        AURoleOptions.EngineerCooldown = OptionCooldown.GetFloat();
        AURoleOptions.EngineerInVentMaxTime = 1f;
    }

    /// <summary>ベントには入らずに爆発する</summary>
    public override bool OnEnterVent(PlayerPhysics physics, int ventId)
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask || !Player.IsAlive()) return false;
        Explode();
        return false;
    }

    private void Explode()
    {
        var pos = Player.GetTruePosition();
        var radius = OptionRadius.GetFloat();
        var suicide = OptionSuicide.GetBool();
        var victims = Main.AllAlivePlayerControls
            .Where(p => !CustomNetObject.Is(p)
                && (p.PlayerId == Player.PlayerId ? suicide : !p.inVent && Vector2.Distance(pos, p.GetTruePosition()) <= radius))
            .OrderBy(p => p.PlayerId == Player.PlayerId) // 自分は最後に
            .ToArray();
        Logger.Info($"{Player.GetNameWithRole()} : 大爆発 (範囲 {radius}・巻き込み {victims.Count(p => p.PlayerId != Player.PlayerId)} 人・自分{(suicide ? "も死ぬ" : "は生き残る")})", nameof(Dynamiter));
        foreach (var pc in Main.AllAlivePlayerControls)
            if (!CustomNetObject.Is(pc) && Vector2.Distance(pos, pc.GetTruePosition()) <= radius + 1f) pc.KillFlash();
        foreach (var pc in victims)
        {
            if (!pc.IsAlive()) continue;
            PlayerState.GetByPlayerId(pc.PlayerId).DeathReason = CustomDeathReason.Bombed;
            pc.SetRealKiller(Player);
            pc.RpcMurderPlayer(pc);
        }
        // 生き残った時は、ベントのボタンのクールを最初から
        if (Player.IsAlive()) Player.RpcResetAbilityCooldown();
        Utils.NotifyRoles();
    }
}
