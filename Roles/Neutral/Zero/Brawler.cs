using AmongUs.GameOptions;

using TownOfHostZero.Modules;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Neutral;

/// <summary>
/// 乱闘者 / Brawler (TOH_Zero・大乱闘モード専用)。大乱闘モードの時だけ、全員に配られる。設定画面には出ない
/// 全員をキルできる。キルしても相手はランダムな場所で生き返る (ストック制でストックが 0 になった時だけ本当に死ぬ)。中身は Modules/BrawlMode.cs
/// </summary>
public sealed class Brawler : RoleBase, IKiller
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Brawler),
            player => new Brawler(player),
            CustomRoles.Brawler,
            () => RoleTypes.Impostor,
            CustomRoleTypes.Neutral,
            (int)Options.offsetId.NeuY + 3000,
            null,
            "乱闘者",
            "#ff3b6b",
            isDesyncImpostor: true
        );
    public Brawler(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.False
    )
    { }

    public float CalculateKillCooldown() => BrawlMode.KillCooldown;
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => true;
    // キルは普通にする。倒された人を生き返らせるのは BrawlMode.InterceptDeath (どの役職のキルでも同じ)
}
