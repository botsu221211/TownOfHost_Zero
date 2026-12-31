using UnityEngine;

namespace TownOfHostZero.Modules;

/// <summary>
/// 名前の送信回数の計測 (TOH_Zero)
/// ・試合中、1 分ごとに「名前を何回送ったか・同じ名前なので送らずに済んだのは何回か・名前の更新(NotifyRoles)を何回したか」をログに出す
/// ・通信が多すぎて重くなっていないかを見るためのもの。ゲームの動きは変えない(数えるだけ)
/// </summary>
public static class NameSendStats
{
    private static int sent;
    private static int skipped;
    private static int notify;
    private static float lastReport = -1f;

    public static void OnSent() { sent++; Tick(); }
    public static void OnSkipped() { skipped++; Tick(); }
    public static void OnNotifyRoles() { notify++; Tick(); }

    private static void Tick()
    {
        var now = Time.realtimeSinceStartup;
        if (lastReport < 0f) { lastReport = now; return; }
        if (now - lastReport < 60f) return;
        if (GameStates.IsInGame)
            Logger.Info($"この {now - lastReport:0} 秒: 名前の送信 {sent}回 / 同じなので送らなかった {skipped}回 / 名前の更新 {notify}回 ({System.Linq.Enumerable.Count(Main.AllPlayerControls)}人・上限 {NameSender.CurrentRate:0}/秒)", nameof(NameSendStats));
        sent = skipped = notify = 0;
        lastReport = now;
    }
}
