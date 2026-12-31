using UnityEngine;

namespace TownOfHostZero.Modules;

/// <summary>
/// 能力を使った時に、その場所に出す絵 (TOH_Zero)。ダミー (CustomNetObject) の名前の文字で描くので、MOD を入れていない人にも見える。
/// 絵は何枚かを順に見せて、最後に消す。送る量を抑えるため、1 回の能力で絵の切り替えは 6 枚まで
/// (イントロ明け 13 秒・会議明け 10 秒はダミーを出せない決まりなので、その間に使った能力には絵が出ない。能力はそのまま動く)
/// </summary>
public static class SkillArt
{
    /// <summary>名前の文字 1em が、マップの上でどれだけの長さか</summary>
    private const float UnitPerEm = 0.161f;
    /// <summary>「○」「●」の丸の直径 (文字の大きさに対する割合)</summary>
    private const float CircleRatio = 0.86f;
    /// <summary>体の足元から見た、絵の真ん中の高さ (ロケット・ブーメランの絵と同じ)</summary>
    private const float OffsetY = 0.36f;
    private const int MaxFrames = 6;

    /// <summary>at に frames を順に出す (全部で seconds 秒)。返した物を Despawn すると途中で消える</summary>
    public static CustomNetObject Play(string name, Vector2 at, float seconds, System.Func<float, string> draw)
    {
        if (!AmongUsClient.Instance.AmHost || seconds <= 0f) return null;
        try
        {
            var obj = CustomNetObject.Create(draw(0f), at + new Vector2(0f, OffsetY), CustomNetObject.ColorBlack, hideBody: true);
            if (obj == null) return null;
            var count = Mathf.Clamp(Mathf.RoundToInt(seconds), 2, MaxFrames);
            for (int i = 1; i < count; i++)
            {
                var progress = i / (count - 1f);
                _ = new LateTask(() => { if (!obj.IsGone) obj.SetLook(CustomNetObject.ColorBlack, draw(progress)); }, seconds * i / count, "");
            }
            _ = new LateTask(() => obj.Despawn(), seconds, $"SkillArt.{name}");
            return obj;
        }
        catch (System.Exception ex) { MatchErrors.Report($"能力の絵 ({name})", ex); return null; }
    }

    /// <summary>半径 radius (マップの長さ) の丸に見える文字の大きさ (em)</summary>
    private static float Em(float radius) => Mathf.Clamp(radius * 2f / UnitPerEm / CircleRatio, 1f, 120f);

    private static NameArt.Builder Canvas(float em) => new(em, em * 0.75f);

    // NameArt.Builder は大きさの半分だけ左へずらすので、真ん中に置くにはその分を戻す
    private static NameArt.Builder Center(this NameArt.Builder b, string glyph, string color, float size, float rotate = 0f)
        => b.Put(glyph, color, size, size / 2f, 0f, rotate);

    /// <summary>特異点の収束: 真ん中に黒い穴。外の輪は引き寄せる範囲から始まり、時間がたつと穴まで縮む</summary>
    public static string BlackHole(float radius, float progress)
    {
        var hole = Em(0.55f + 0.25f * progress);
        var ring = Mathf.Lerp(Em(radius), hole * 1.5f, progress);
        return Canvas(Em(radius))
            .Center("○", progress > 0.7f ? "#ff5c7a" : "#04C7B7", ring)
            .Center("○", "#04C7B788", Mathf.Lerp(ring, hole, 0.5f))
            .Center("＊", "#8ffff4", hole * 1.5f, 200f * progress)
            .Center("●", "#04C7B7", hole * 1.12f)
            .Center("●", "#05070d", hole)
            .Build();
    }

    /// <summary>シスターの祈り: 広がっていく光の輪と十字</summary>
    public static string Prayer(float progress)
    {
        var glow = Em(0.7f + 0.8f * progress);
        return Canvas(Em(1.6f))
            .Center("●", "#b9a7ff33", glow)
            .Center("○", "#b9a7ff", glow)
            .Center("○", "#fff2b0", glow * 0.72f)
            .Center("＋", "#ffffff", Em(0.45f))
            .Build();
    }
}
