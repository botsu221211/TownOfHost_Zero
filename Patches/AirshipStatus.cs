using HarmonyLib;

using TownOfHostZero.Roles.Core;
using TownOfHostZero.Patches;

namespace TownOfHostZero
{
    //参考元:https://github.com/yukieiji/ExtremeRoles/blob/master/ExtremeRoles/Patches/AirShipStatusPatch.cs
    [HarmonyPatch(typeof(AirshipStatus), nameof(AirshipStatus.PrespawnStep))]
    public static class AirshipStatusPrespawnStepPatch
    {
        public static bool Prefix()
        {
            if (PlayerControl.LocalPlayer.Is(CustomRoles.GM) && // GMは湧き画面をスキップ
                !RandomSpawn.CustomNetworkTransformPatch.FirstTP[PlayerControl.LocalPlayer.PlayerId])
                return false;

            return true;
        }
    }
}