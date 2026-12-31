using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;
using static TownOfHostZero.Translator;

namespace TownOfHostZero.Roles.Impostor
{
    public sealed class RiftKiller : RoleBase, IImpostor
    {
        public static readonly SimpleRoleInfo RoleInfo =
            SimpleRoleInfo.Create(
                typeof(RiftKiller),
                player => new RiftKiller(player),
                CustomRoles.RiftKiller,
                () => RoleTypes.Phantom,
                CustomRoleTypes.Impostor,
                (int)Options.offsetId.ImpY + 3100,
                SetupOptionItem,
                "リフトキラー"
            );
        public RiftKiller(PlayerControl player)
            : base(RoleInfo, player)
        {
            KillCooldown = OptionKillCooldown.GetFloat();
            if (KillCooldown == 0f) KillCooldown = 0.01f;
        }
        private static OptionItem OptionKillCooldown; static float KillCooldown;
        private static void SetupOptionItem()
        {
            OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.Cooldown, new(0f, 180f, 0.5f), 30f, false)
                .SetValueFormat(OptionFormat.Seconds);
        }
        public override void ApplyGameOptions(IGameOptions opt)
        {
            AURoleOptions.PhantomCooldown = KillCooldown;
        }
        public bool CanKill => false;
        public override bool OnCheckVanish(ref float killCooldown, ref bool ResetCooldown)
        {
            ResetCooldown = true;
            var targetlist =
                Main.AllAlivePlayerControls.Where(p =>
                p != null && !p.inVent && !p.inMovingPlat && !p.onLadder && !p.walkingToVent && !Is(p))
                .OrderBy(p => Vector2.Distance(Player.GetTruePosition(), p.GetTruePosition()));
            if (!targetlist.Any())
            {
                ResetCooldown = false;
                return false;
            }
            var target = targetlist.FirstOrDefault();
            if (target == null)
            {
                ResetCooldown = false;
                return false;
            }
            // 裂け目を開いて (自分の名前は裂け目・相手の名前は割れたガラスの絵)、少し後に相手の所へ飛んでキル
            Modules.RiftFx.Strike(Player, target);
            return false;
        }
        public override string GetAbilityButtonText() => GetString(StringNames.KillLabel);
    }
}
