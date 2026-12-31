using HarmonyLib;

namespace TownOfHostZero;

/// <summary>TOH_Zero: 起動時のロゴ画面の「最低でもこの秒数は見せる」待ちをなくす (読み込みが終わればすぐホームへ)</summary>
[HarmonyPatch(typeof(SplashManager), nameof(SplashManager.Start))]
public static class FastSplash
{
    public static void Prefix(SplashManager __instance)
    {
        Logger.Info($"ロゴ画面の最低待ち {__instance.minimumSecondsBeforeSceneChange}秒 → 0秒", "BootTime");
        __instance.minimumSecondsBeforeSceneChange = 0f;
    }
}
