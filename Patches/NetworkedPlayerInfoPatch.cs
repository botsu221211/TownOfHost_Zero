//参考：TOH-K
using HarmonyLib;

namespace TownOfHostZero;



[HarmonyPatch(typeof(NetworkedPlayerInfo), nameof(NetworkedPlayerInfo.Serialize))]
class GameDataSerializePatch
{

    public static int SerializeMessageCount;

    public static bool DontTouch;

    public static bool Prefix(NetworkedPlayerInfo __instance, ref bool __result, out string __state)
    {
        __state = null;
        if (AmongUsClient.Instance == null || !GameStates.IsInGame)
        {
            __result = true;
            return true;
        }
        // ダミー(CustomNetObject)の見た目を送る間は、ホストの名前を絵に書き換えたまま送る必要があるので触らない
        // マッドアンノウンが1人あてに送るデータも、書き換えたまま送る
        if (CustomNetObject.SerializingSprite || Roles.Madmate.MadUnknown.SerializingDisguise)
        {
            __result = true;
            return true;
        }
        if (DontTouch)
        {
            __instance.ClearDirtyBits();
            __result = false;
            return false;
        }
        if (SerializeMessageCount > 0)
        {
            __result = true;
            MaskName(__instance, out __state);
            restoreColor = Roles.Madmate.MadUnknown.SwapToOriginalColor(__instance);
            return true;
        }

        if (Options.CurrentGameMode != CustomGameMode.Standard
            || !GameStates.IsMeeting
            || ExileController.Instance != null
            || AntiBlackout.IsCached)
        {
            MaskName(__instance, out __state);
            restoreColor = Roles.Madmate.MadUnknown.SwapToOriginalColor(__instance);
            return true;
        }
        __instance.ClearDirtyBits();
        __result = false;
        return false;
    }

    /// <summary>マッドアンノウンで変えた色を、送った後にホストのデータへ戻すための値</summary>
    private static int? restoreColor;

    public static void Postfix(NetworkedPlayerInfo __instance, string __state, bool __result)
    {
        if (__state != null) __instance.DefaultOutfit.PlayerName = __state;
        if (restoreColor is { } color && __instance?.DefaultOutfit != null) __instance.DefaultOutfit.ColorId = color;
        restoreColor = null;
        if (!__result || __instance == null || CustomNetObject.SerializingSprite || Roles.Madmate.MadUnknown.SerializingDisguise) return;
        if (!AmongUsClient.Instance || !AmongUsClient.Instance.AmHost || !GameStates.IsInGame) return;
        Modules.RpcTrace.Other($"Data({__instance.PlayerId})", __instance.NetId);
        // マッドアンノウンに姿を変えられた人のデータが送られたら、ほかの人の画面の色・名前をかけ直す
        Roles.Madmate.MadUnknown.OnDataSerialized(__instance.PlayerId);
        // データが届くと、その人の名前が全員の画面でマーク(印)の無い名前に戻るので、名前を送り直す
        NameResync.Request(__instance.PlayerId);
        // データには役職も入っている。番犬(噛み殺しモード)やジャッカルなどの画面で、インポスターをクルーに見せ直す
        Roles.Crewmate.GuardDog.OnDataSerialized(__instance.Object);
    }

    private static void MaskName(NetworkedPlayerInfo info, out string original)
    {
        original = null;
        if (!AmongUsClient.Instance.AmHost) return;
        // ホストの画面の名前(ホストから見えている役職など)が入ったまま全員に送られると、
        // 役職が全員に透けてしまう。ホストが生きていても死んでいても、送る時は本当の名前に戻す
        if (PlayerControl.LocalPlayer == null) return;
        if (Camouflage.IsCamouflage || MushroomMixupUpdateSystemPatch.InSabotage) return;
        if (Main.AllPlayerNames == null || !Main.AllPlayerNames.TryGetValue(info.PlayerId, out var realName)) return;
        // マッドアンノウンに姿を変えられた人は、本当の名前ではなく「？？？」で送る(送り直しで名前が戻らないように)
        if (Roles.Madmate.MadUnknown.IsDisguised(info.PlayerId)) realName = "？？？";
        var outfit = info.DefaultOutfit;
        if (outfit == null || outfit.PlayerName == realName) return;
        original = outfit.PlayerName;
        outfit.PlayerName = realName;
    }
}

[HarmonyPatch(typeof(NetworkedPlayerInfo), nameof(NetworkedPlayerInfo.MarkDirty))]
class NetworkedPlayerInfoMarkDirtyPatch
{
    public static bool Prefix() => GameDataSerializePatch.DontTouch is false;
}
/// <summary>
/// ある人のデータが送られると、全員の画面でその人の名前がデータの名前(マークなどの無い名前)に戻る。
/// ホストは「前と同じ名前なら送らない」ので、その人の名前を送り直す(マークが消えたままにならないように)
/// </summary>
public static class NameResync
{
    private static readonly System.Collections.Generic.HashSet<byte> pending = new();
    private static bool scheduled;
    private static float lastRunAt = -100f;
    /// <summary>
    /// 送り直しの最短間隔(秒)。1 回の送り直しで「人数 × 人数」個の名前を送るので、続けて何回も送ると
    /// 公式サーバーに送りすぎ(Hacking)で切断される(15 人だと 1 回 210 個。試合の始まりはデータが何度も送られる)
    /// </summary>
    private const float MinInterval = 1.5f;

    public static void Request(byte playerId)
    {
        if (!AmongUsClient.Instance || !AmongUsClient.Instance.AmHost || !GameStates.IsInGame) return;
        pending.Add(playerId);
        if (scheduled) return;
        scheduled = true;
        Schedule(0.3f);
    }

    private static void Schedule(float delay)
    {
        _ = new LateTask(() =>
        {
            if (!GameStates.IsInGame || Main.LastNotifyNames == null) { pending.Clear(); scheduled = false; return; }
            // イントロの間は送らない(イントロの間はデータが何度も送られる。終わってからまとめて 1 回だけ送る)
            if (!Main.introDestroyed)
            {
                Schedule(0.5f);
                return;
            }
            // 前の送り直しから間を空ける(その間に来た分はまとめて送る)
            var wait = lastRunAt + MinInterval - UnityEngine.Time.realtimeSinceStartup;
            if (wait > 0.05f)
            {
                Schedule(wait);
                return;
            }
            scheduled = false;
            lastRunAt = UnityEngine.Time.realtimeSinceStartup;
            foreach (var id in pending)
            {
                foreach (var seer in Main.AllPlayerControls)
                {
                    // ホスト自身の画面は送り直さない(ホストの名前を変えるとデータがまた送られて繰り返すため)
                    if (seer == null || seer.AmOwner || seer.PlayerId == id) continue;
                    Main.LastNotifyNames[(id, seer.PlayerId)] = null;
                }
            }
            pending.Clear();
            Utils.NotifyRoles(isForMeeting: GameStates.IsMeeting);
        }, delay, "NameResync");
    }
}

