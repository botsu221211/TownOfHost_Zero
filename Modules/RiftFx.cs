using System.Collections.Generic;
using UnityEngine;

namespace TownOfHostZero.Modules;

/// <summary>
/// リフトキラーの裂け目の演出 (TOH_Zero)。全員の画面に名前の絵で出す:
///   開く (OpenTime 秒): リフトキラーの名前が紫の裂け目になり、狙われた人の名前が割れたガラス (空間のひび) になる
///   キル: リフトキラーが相手の所へ飛んでキルする (本編のキルの動き)
///   閉じる (CloseTime 秒): 着いた所でリフトキラーの名前が、閉じていく暗い裂け目になる
/// 開いている間に会議になったり、どちらかが死んだり、相手がベント・はしご・昇降機に入ったりしたらキルしない
/// </summary>
public static class RiftFx
{
    private const float OpenTime = 0.3f, CloseTime = 0.45f;
    private enum Look { Open, Close, Crack }
    private static readonly Dictionary<byte, Look> looks = new();

    [Attributes.GameModuleInitializer]
    public static void Init() => looks.Clear();

    public static void Strike(PlayerControl killer, PlayerControl target)
    {
        looks[killer.PlayerId] = Look.Open;
        looks[target.PlayerId] = Look.Crack;
        Logger.Info($"{killer.GetNameWithRole()} が裂け目を開いた → {target.GetNameWithRole()}", nameof(RiftFx));
        Utils.NotifyRoles(ForceLoop: true, SpecifyTarget: killer);
        Utils.NotifyRoles(ForceLoop: true, SpecifyTarget: target);
        _ = new LateTask(() =>
        {
            var killed = false;
            try
            {
                looks.Remove(target.PlayerId);
                if (GameStates.IsInTask && killer.IsAlive() && target.IsAlive()
                    && !target.inVent && !target.inMovingPlat && !target.onLadder && !target.walkingToVent)
                {
                    looks[killer.PlayerId] = Look.Close;
                    killer.RpcMurderPlayerV2(target);
                    killed = true;
                }
                else Logger.Info($"{target.GetNameWithRole()} へのリフトキルは止まった", nameof(RiftFx));
            }
            catch (System.Exception ex) { Logger.Exception(ex, nameof(RiftFx)); }
            if (!killed)
            {
                looks.Remove(killer.PlayerId);
                if (GameStates.IsInTask) Utils.NotifyRoles(ForceLoop: true);
                return;
            }
            Utils.NotifyRoles(ForceLoop: true, SpecifyTarget: killer);
            _ = new LateTask(() =>
            {
                looks.Remove(killer.PlayerId);
                if (GameStates.IsInTask) Utils.NotifyRoles(ForceLoop: true, SpecifyTarget: killer);
            }, CloseTime, "RiftFx.Close");
        }, OpenTime, "RiftFx.Open");
    }

    /// <summary>名前を裂け目・ひびの絵にする (WaveCannonBeam.TryGetName から)</summary>
    public static bool TryGetName(PlayerControl target, out string name)
    {
        name = null;
        if (target == null || !looks.TryGetValue(target.PlayerId, out var look)) return false;
        name = look switch
        {
            Look.Open => openArt ??= Tear(true),
            Look.Close => closeArt ??= Tear(false),
            _ => crackArt ??= Crack(),
        };
        return true;
    }

    private static string openArt, closeArt, crackArt;

    /// <summary>体の前に縦の裂け目。open なら明るい縁と白い芯、閉じる時は細く暗い</summary>
    private static string Tear(bool open)
    {
        var y = NameArt.Body;
        Vector2[] pts = { new(0.1f, y + 2.3f), new(-0.3f, y + 1.3f), new(0.25f, y + 0.3f), new(-0.25f, y - 0.8f), new(0.2f, y - 1.8f), new(0f, y - 2.4f) };
        var b = new NameArt.Builder();
        // 名前は 1000 バイトより十分小さくする (文字 1 つで 60 バイトくらい。10 個前後まで)
        b.Put("●", open ? "#a3f6" : "#5287", open ? 3.6f : 2.4f, 0f, y);
        Segments(b, pts, open ? "#e7f" : "#71a", open ? 1.2f : 1f);
        if (open) b.Put("●", "#fff", 0.6f, 0f, y);
        return b.Build();
    }

    /// <summary>空間のひび: 体の真ん中から割れたガラスのように線が広がる</summary>
    private static string Crack()
    {
        var y = NameArt.Body;
        var b = new NameArt.Builder();
        b.Put("●", "#cff4", 3.4f, 0f, y);
        float[] angles = { 18f, 72f, 128f, 196f, 252f, 318f };
        float[] lengths = { 1.7f, 1.3f, 1.8f, 1.5f, 1.9f, 1.4f };
        for (var i = 0; i < angles.Length; i++)
        {
            var dir = new Vector2(Mathf.Cos(angles[i] * Mathf.Deg2Rad), Mathf.Sin(angles[i] * Mathf.Deg2Rad));
            var mid = dir * lengths[i] / 2f;
            b.Put("━", "#eff", lengths[i], mid.x, y + mid.y, angles[i]);
        }
        b.Put("●", "#fff", 0.5f, 0f, y);
        return b.Build();
    }

    private static void Segments(NameArt.Builder b, Vector2[] pts, string color, float scale)
    {
        for (var i = 0; i < pts.Length - 1; i++)
        {
            var d = pts[i + 1] - pts[i];
            var mid = (pts[i] + pts[i + 1]) / 2f;
            b.Put("━", color, d.magnitude * 1.1f * scale, mid.x, mid.y, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }
    }
}
