using System;
using System.Collections.Generic;
using UnityEngine;

namespace TownOfHostZero.Modules;

/// <summary>
/// キルフラッシュが同じ人に続けて起きた時のまとめ役 (TOH_Zero)
/// ・光っている間にもう一度光らせると、リアクターを重ねて鳴らしたり、止まっているリアクターを直したりする通信になり、
///   ゲストが「不正」として落とされることがあった
/// ・光っている間は新しく光らせず、終わる時間だけ延ばす。最後の 1 回の終わりにだけ元に戻す
/// </summary>
public static class KillFlashGuard
{
    private static readonly Dictionary<byte, float> reactorEnd = new();
    private static readonly Dictionary<byte, float> blackoutEnd = new();

    /// <summary>リアクターを光らせる。もう光っていれば延ばすだけ。終わったら onEnd を 1 回だけ呼ぶ</summary>
    public static void Reactor(PlayerControl pc, float seconds, Action start, Action onEnd)
        => Extend(reactorEnd, pc, seconds, start, onEnd, "KillFlashGuard.Reactor");

    /// <summary>真っ暗にする。もう暗ければ延ばすだけ。終わったら onEnd を 1 回だけ呼ぶ</summary>
    public static void Blackout(PlayerControl pc, float seconds, Action start, Action onEnd)
        => Extend(blackoutEnd, pc, seconds, start, onEnd, "KillFlashGuard.Blackout");

    private static void Extend(Dictionary<byte, float> ends, PlayerControl pc, float seconds, Action start, Action onEnd, string name)
    {
        if (pc == null) return;
        var id = pc.PlayerId;
        var now = Time.realtimeSinceStartup;
        var active = ends.TryGetValue(id, out var end) && end > now;
        ends[id] = Mathf.Max(active ? end : 0f, now + seconds);
        if (active) return; // もう光っている (終わりの予定は下の LateTask が延ばしてくれる)
        start();
        WaitEnd(ends, id, onEnd, seconds, name);
    }

    private static void WaitEnd(Dictionary<byte, float> ends, byte id, Action onEnd, float wait, string name)
    {
        _ = new LateTask(() =>
        {
            if (!ends.TryGetValue(id, out var end)) return;
            var left = end - Time.realtimeSinceStartup;
            if (left > 0.05f) { WaitEnd(ends, id, onEnd, left, name); return; } // 延ばされた
            ends.Remove(id);
            onEnd();
        }, wait, name);
    }
}
