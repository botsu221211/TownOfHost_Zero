using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Roles.Madmate;

/// <summary>
/// マッド自爆魔 / MadSelfBomber (TOH_Zero・ネタ役)
/// 「いっけーーっ！！」
/// ・ペットを撫でると自爆して、範囲の中の人を全員巻き込んで死ぬ
/// ・設定で、インポスター・マッドメイトを巻き込むかを決められる
/// </summary>
public sealed class MadSelfBomber : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(MadSelfBomber),
            player => new MadSelfBomber(player),
            CustomRoles.MadSelfBomber,
            () => RoleTypes.Engineer,
            CustomRoleTypes.Madmate,
            (int)Options.offsetId.MadY + 1300,
            SetupOptionItem,
            "マッド自爆魔",
            introSound: () => GetIntroSound(RoleTypes.Impostor)
        );
    public MadSelfBomber(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
    }

    private static OptionItem OptionCooldown, OptionRadius, OptionHitImpostor, OptionHitMadmate;
    enum OptionName
    {
        MadSelfBomberCooldown,
        MadSelfBomberRadius,
        MadSelfBomberHitImpostor,
        MadSelfBomberHitMadmate,
    }
    private static void SetupOptionItem()
    {
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 10, OptionName.MadSelfBomberCooldown, new(0f, 255f, 0.5f), 20f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionRadius = FloatOptionItem.Create(RoleInfo, 11, OptionName.MadSelfBomberRadius, new(0.1f, 5f, 0.05f), 1f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionHitImpostor = BooleanOptionItem.Create(RoleInfo, 12, OptionName.MadSelfBomberHitImpostor, true, false);
        OptionHitMadmate = BooleanOptionItem.Create(RoleInfo, 13, OptionName.MadSelfBomberHitMadmate, true, false);
        Options.SetUpAddOnOptions(RoleInfo.ConfigId + 20, RoleInfo.RoleName, RoleInfo.Tab);
    }

    // ベントのボタンに自爆のクールを出す (マッドメイトの共通のベントのクールより後に上書きされる)
    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.EngineerCooldown = OptionCooldown.GetFloat();

    // ───── ペットで自爆 ─────
    public override bool UsePetAbility => Player.IsAlive();
    public override float PetCooldown => OptionCooldown.GetFloat();
    public override void OnPet()
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask || !Player.IsAlive()) return;
        var pos = Player.GetTruePosition();
        var radius = OptionRadius.GetFloat();
        var victims = Main.AllAlivePlayerControls
            .Where(p => !CustomNetObject.Is(p) && !p.inVent
                && (p.PlayerId == Player.PlayerId || Vector2.Distance(pos, p.GetTruePosition()) <= radius))
            .Where(p =>
            {
                if (p.PlayerId == Player.PlayerId) return true;
                var type = p.GetCustomRole().GetCustomRoleTypes();
                if (type == CustomRoleTypes.Impostor) return OptionHitImpostor.GetBool();
                if (type == CustomRoleTypes.Madmate) return OptionHitMadmate.GetBool();
                return true;
            })
            .OrderBy(p => p.PlayerId == Player.PlayerId) // 自分は最後に
            .ToArray();
        Logger.Info($"{Player.GetNameWithRole()} : 自爆 (範囲 {radius}・巻き込み {victims.Length - 1} 人)", nameof(MadSelfBomber));
        foreach (var pc in Main.AllAlivePlayerControls)
            if (!CustomNetObject.Is(pc) && Vector2.Distance(pos, pc.GetTruePosition()) <= radius + 1f) pc.KillFlash();
        foreach (var pc in victims)
        {
            if (!pc.IsAlive()) continue;
            PlayerState.GetByPlayerId(pc.PlayerId).DeathReason = CustomDeathReason.Bombed;
            pc.SetRealKiller(Player);
            pc.RpcMurderPlayer(pc);
        }
        // 自爆で全員死んだ時、ほかに勝った陣営がなければインポスター陣営の勝ち (自爆魔と同じ)
        if (!Main.AllAlivePlayerControls.Any() && CustomWinnerHolder.WinnerTeam == CustomWinner.Default)
            CustomWinnerHolder.ResetAndSetWinner(CustomWinner.Impostor);
        Utils.NotifyRoles();
    }
}
