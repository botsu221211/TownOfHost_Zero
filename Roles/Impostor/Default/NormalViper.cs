using AmongUs.GameOptions;

using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Impostor;

public sealed class NormalViper : RoleBase, IImpostor
{
    public static readonly SimpleRoleInfo RoleInfo =
         SimpleRoleInfo.Create(
            typeof(NormalViper),
            player => new NormalViper(player),
            CustomRoles.NormalViper,
            () => RoleTypes.Viper,
            CustomRoleTypes.Impostor,
            (int)Options.offsetId.ImpDefault + 300,
            SetupOptionItem,
            "バイパー"
        );
    public NormalViper(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        viperDissolveTime = OptionViperDissolveTime.GetFloat();
        player.SetKillCooldown();
    }
    private static OptionItem OptionViperDissolveTime;
    enum OptionName
    {
        ViperDissolveTime,
    }
    private static float viperDissolveTime;
    public static float DissolveTime => OptionViperDissolveTime?.GetFloat() ?? 30f;

    // キルの方法が普通と違う役職にも、キルクールの設定を付ける (TOH_Zero)
    private static OptionItem OptionKillCooldown;
    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(2.5f, 180f, 2.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionViperDissolveTime = FloatOptionItem.Create(RoleInfo, 3, OptionName.ViperDissolveTime, new(5f, 90f, 5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
    }

    public override void ApplyGameOptions(IGameOptions opt)
    {
        AURoleOptions.ViperDissolveTime = viperDissolveTime;
    }
}