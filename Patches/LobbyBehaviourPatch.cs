using HarmonyLib;

namespace TownOfHostZero;

// https://github.com/SuperNewRoles/SuperNewRoles/blob/master/SuperNewRoles/Patches/LobbyBehaviourPatch.cs
[HarmonyPatch(typeof(LobbyBehaviour))]
public class LobbyBehaviourPatch
{
    [HarmonyPatch(nameof(LobbyBehaviour.Update)), HarmonyPostfix]
    public static void UpdatePostfix(LobbyBehaviour __instance)
    {
        // 消えかけの音の名前を読むとゲーム側で例外が出ることがあるので、読めない音は飛ばす
        System.Func<ISoundPlayer, bool> lobbybgm = x =>
        {
            try { return x != null && x.Name == "MapTheme"; }
            catch { return false; }
        };
        ISoundPlayer MapThemeSound = SoundManager.Instance.soundPlayers.Find(lobbybgm);
        if (Main.IsMuteLobbyBGM.Value)
        {
            if (MapThemeSound == null) return;
            SoundManager.Instance.StopNamedSound("MapTheme");
        }
        else
        {
            if (MapThemeSound != null) return;
            SoundManager.Instance.CrossFadeSound("MapTheme", __instance.MapTheme, 0.5f);
        }
    }
}