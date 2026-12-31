using System.Collections.Generic;
using System.Text;
using UnityEngine;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// ゼウスの天罰の稲妻 (TOH_Zero)。天罰が当たった時:
///   天罰を受けた人の名前が「空から体まで落ちる稲妻」の絵になる (全員の画面)
///   Delay 秒後にキルする (稲妻が見えてから倒れる)。その間に会議になったり、どちらかが死んだりしたらキルしない
/// 絵は名前の文字で描く (WaveCannonBeam.TryGetName から呼ぶ)
/// </summary>
public static class ZeusBolt
{
    private const float Delay = 0.45f;
    /// <summary>稲妻を受けている人</summary>
    private static readonly HashSet<byte> striking = new();

    [Attributes.GameModuleInitializer]
    public static void Init() => striking.Clear();

    public static void Strike(PlayerControl zeus, PlayerControl target)
    {
        if (zeus == null || target == null) return;
        striking.Add(target.PlayerId);
        Logger.Info($"{zeus.GetNameWithRole()} が {target.GetNameWithRole()} に稲妻を落とした", nameof(ZeusBolt));
        Utils.NotifyRoles(ForceLoop: true, SpecifyTarget: target);
        _ = new LateTask(() =>
        {
            try
            {
                if (GameStates.IsInTask && zeus.IsAlive() && target.IsAlive())
                {
                    CustomRoleManager.CheckMurderInfos[zeus.PlayerId] = new MurderInfo(zeus, target, zeus, target);
                    zeus.RpcMurderPlayer(target);
                }
                else Logger.Info($"{target.GetNameWithRole()} への稲妻は、倒す前に止まった", nameof(ZeusBolt));
            }
            catch (System.Exception ex) { Logger.Exception(ex, nameof(ZeusBolt)); }
            finally
            {
                striking.Remove(target.PlayerId);
                if (GameStates.IsInTask) Utils.NotifyRoles(ForceLoop: true, SpecifyTarget: target);
            }
        }, Delay, "ZeusBolt");
    }

    /// <summary>天罰を受けている人の名前を稲妻の絵にする (全員の画面)</summary>
    public static bool TryGetName(PlayerControl target, out string name)
    {
        name = null;
        if (target == null || !striking.Contains(target.PlayerId)) return false;
        name = Art;
        return true;
    }

    /******** 絵 ********/
    // 名前の文字の位置を 0 として、上が + (単位は名前の文字 1 文字の大きさ em)。体の真ん中は約 -3.6
    // 執行官の銃と同じく、上下に同じだけ離れた透明な文字を置いて、名前の真ん中 (= 頭の上) を動かさない
    private const float LineWidth = 13f, PadReach = 10f, PadSize = 0.5f, GlyphMidY = 0.33f, NoAdvance = 0.001f;
    /// <summary>稲妻の折れ目 (上から下へ)。最後が体の真ん中</summary>
    private static readonly Vector2[] BoltPoints =
    {
        new(0.4f, 8f), new(-0.7f, 6.1f), new(0.6f, 4.3f), new(-0.6f, 2.4f),
        new(0.5f, 0.5f), new(-0.4f, -1.6f), new(0f, -3.6f),
    };
    private static string art;
    private static string Art => art ??= BuildArt();

    private static string BuildArt()
    {
        var sb = new StringBuilder();
        float curSize = -1f, curRot = 0f;
        string curColor = null, curMono = null;
        void Put(string glyph, string color, float size, float centerX, float y, float rotate, float cell)
        {
            // 文字は置いた位置から大きさの半分だけ右に出るので、真ん中から半分戻した所に置く (幅を決めた文字は行の端の透明な文字だけ)
            if (size != curSize) { sb.Append("<size=").Append(F(size * 100f)).Append("%>"); curSize = size; }
            var mono = cell == NoAdvance ? "0.001" : F(cell / size);
            if (mono != curMono) { sb.Append("<mspace=").Append(mono).Append("em>"); curMono = mono; }
            var left = cell == NoAdvance ? centerX - size / 2f : centerX;
            sb.Append("<pos=").Append(F(left / size)).Append("em>");
            sb.Append("<voffset=").Append(F((y - GlyphMidY * size) / size)).Append("em>");
            if (rotate != curRot) { sb.Append(rotate == 0f ? "</rotate>" : $"<rotate={F(rotate)}>"); curRot = rotate; }
            if (color != curColor) { sb.Append('<').Append(color).Append('>'); curColor = color; }
            sb.Append(glyph);
        }
        var half = LineWidth / 2f;
        Put("■", "#0000", PadSize, 0f, PadReach, 0f, PadSize); // 上の透明な文字 (行の始まり)
        // 当たった所の光 (稲妻の後ろ)
        var hit = BoltPoints[^1];
        Put("●", "#9cf6", 3.2f, half + hit.x, hit.y, 0f, NoAdvance);
        // 稲妻: 折れ目の間を、回した太い横線 1 本ずつでつなぐ (名前は 1000 バイトより十分小さくするので、外側の光の線は付けない)
        for (var i = 0; i < BoltPoints.Length - 1; i++)
        {
            var a = BoltPoints[i];
            var b = BoltPoints[i + 1];
            var d = b - a;
            var mid = (a + b) / 2f;
            var angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            Put("━", "#eef", d.magnitude * 1.15f, half + mid.x, mid.y, angle, NoAdvance);
        }
        Put("●", "#fff", 1.3f, half + hit.x, hit.y, 0f, NoAdvance);
        Put("■", "#0000", PadSize, LineWidth - PadSize, -PadReach, 0f, PadSize); // 下の透明な文字 (行の終わり)
        var s = sb.ToString();
        Logger.Info($"稲妻の絵: {Encoding.UTF8.GetByteCount(s)} バイト", nameof(ZeusBolt));
        return s;
    }

    private static string F(float v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
}
