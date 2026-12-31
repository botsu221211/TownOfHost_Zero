using AmongUs.GameOptions;
using System.Linq;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

public static class JackalTeamSync
{
    public static bool IsJackalCamp(PlayerControl pc)
    {
        return pc != null && pc.GetCustomRole().GetRoleInfo()?.CountType == CountTypes.Jackal;
    }

    public static void SyncAll()
    {
        if (!AmongUsClient.Instance.AmHost) return;

        var jackals = Main.AllPlayerControls
            .Where(pc => pc != null && pc.Data != null && !pc.Data.Disconnected && IsJackalCamp(pc))
            .ToList();

        int count = 0;
        foreach (var viewer in jackals)
        {
            var clientId = viewer.GetClientId();
            if (clientId == -1) continue;

            foreach (var target in jackals)
            {
                if (target.PlayerId == viewer.PlayerId) continue;
                target.RpcSetRoleDesync(RoleTypes.Impostor, clientId);
                count++;
            }
        }
        Logger.Info($"ジャッカル陣営の仲間視認を同期 ({jackals.Count}人, {count}件)", "JackalTeamSync");
    }
}
