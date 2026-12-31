using HarmonyLib;
using AmongUs.GameOptions;

namespace TownOfHostZero.Patches
{
    [HarmonyPatch(typeof(LogicOptions), nameof(LogicOptions.GetKillDistance))]
    class LogicOptionsGetKillDistancePatch
    {
        
        public static bool Prefix(LogicOptions __instance, ref float __result)
        {
            try
            {
                if (__instance == null)
                {
                    __result = 1.0f; 
                    return false; 
                }

                
                try
                {
                    var mgr = GameOptionsManager.Instance;
                    if (mgr != null && mgr.CurrentGameOptions != null)
                    {
                        // 設定(と役職ごとに変えた値)のキル距離を返す。前は常に 1.0(短い)を返していて、設定を変えても効かなかった
                        var distances = NormalGameOptionsV12.KillDistances;
                        __result = distances[UnityEngine.Mathf.Clamp(mgr.CurrentGameOptions.GetInt(Int32OptionNames.KillDistance), 0, distances.Length - 1)];
                        return false;
                    }
                }
                catch (System.Exception swallowedEx) { Logger.Swallowed(swallowedEx); }

                
                return true;
            }
            catch (System.Exception ex)
            {
                Logger.Exception(ex, "LogicOptionsGetKillDistancePatch");
                __result = 1.0f;
                return false;
            }
        }
    }
}
