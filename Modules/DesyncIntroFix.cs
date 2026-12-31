using AmongUs.GameOptions;
using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// イントロの前に、インポスターのファントムの役職を全員に送り直している (onGameStartedPatch)。
/// これが、本人の画面でだけインポスターの役職 (執行官・ノックアウター・シェリフなど) にも届き、
/// その人のイントロに本当のインポスターが仲間として出ていた (報告 2026-12-15)。
/// 送った直後に、その人たちにだけ「クルー」と送り直す (TOH_Zero)
/// </summary>
public static class DesyncIntroFix
{
    public static void HideFromDesyncImpostors(PlayerControl impostor)
    {
        foreach (var seer in Main.AllPlayerControls)
        {
            if (seer == null || seer.PlayerId == impostor.PlayerId || CustomNetObject.Is(seer)) continue;
            if (seer.GetCustomRole().GetRoleInfo()?.IsDesyncImpostor != true) continue;
            var clientId = seer.GetClientId();
            if (clientId == -1) continue;
            impostor.RpcSetRoleDesync(RoleTypes.Crewmate, clientId);
        }
    }
}
