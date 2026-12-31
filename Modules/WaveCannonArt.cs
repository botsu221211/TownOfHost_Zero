using System.Globalization;
using System.Text;
using UnityEngine;

namespace TownOfHostZero.Modules;

/// <summary>
/// 波動砲の砲台の絵 (SuperNewRoles の波動砲に寄せる)。ダミー (CustomNetObject) の名前の文字で描く。
/// タイヤ 3 つ・台形の車体・四角の砲塔 (撃つ方に出っ張り)・ハッチだけのシンプルな形。車体は撃つ人の体の色 (明るい斜めの帯を入れる)。
/// ほかに、ビームの出口に水色の丸を名前の文字で描く
/// </summary>
public static class WaveCannonArt
{
    private static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

    /// <summary>絵の横の幅・上下の透明な文字の高さ (em。大きい文字の行の高さがはみ出さない大きさ)</summary>
    private const float LineWidth = 16f, PadReach = 14f;
    /// <summary>
    /// 砲台の部品 (右向き・奥から順)。小さい■を並べると 1 個ずつに黒い縁が付いてドット絵に見えるので、大きい文字を少しだけ重ねる。
    /// 位置と大きさは SuperNewRoles の砲台の絵から測った。x・y は文字の形の真ん中 (em。x は絵の真ん中が 0、y は砲身のあたりが 0)
    /// </summary>
    private static readonly (string g, char color, float size, float x, float y, float rotate)[] CannonParts =
    {
        ("▃", 'D', 4f, -3.9f, 4.4f, -62f),       // ハッチ (左上に開いたふた)
        ("▃", 'G', 4f, 4.3f, 0.3f, 0f),          // 砲身
        ("●　●", 'K', 4f, 0f, -5.1f, 0f),        // キャタピラ (両端の丸と、間の帯)
        ("▂", 'K', 8f, 0f, -5.7f, 0f),
        ("●　●　●", 'W', 2f, 0f, -5.7f, 0f),     // 車輪
        ("▲", 'B', 8.3f, 2.2f, -1.42f, 0f),      // 車体の右半分・左半分 (とがった先は砲塔の後ろに隠れて、台形に見える)
        ("▲", 'B', 8.3f, -2.2f, -1.42f, 0f),
        ("▄", 'B', 8.8f, 0f, 0.3f, 0f),          // 砲塔
        ("▂", 'L', 4.1f, -0.9f, 0.3f, -60f),     // 砲塔の斜めの帯
        ("▂", 'L', 2.7f, 1f, -3.4f, -60f),       // 車体の斜めの帯 (左右の半分の継ぎ目を隠す)
    };

    /// <summary>右向き (砲身が右) の砲台。left なら左右を反転する</summary>
    public static string Cannon(Color body, bool left)
    {
        string Paint(char c) => c switch
        {
            'B' => Hex(body),
            'D' => Hex(Color.Lerp(body, Color.black, 0.35f)),
            'L' => Hex(Color.Lerp(body, Color.white, 0.55f)),
            'G' => "#ccd",
            'W' => "#555",
            _ => "#111",
        };
        var sb = new StringBuilder();
        string curColor = null;
        float curSize = -1f, curY = float.NaN, curRotate = 0f;
        // 文字は <pos> と <voffset> で 1 つずつ置く。見た目の包みは 1000 バイトまでなので、変わった所だけ書く
        void Put(string g, string color, float size, float x, float y, float rotate)
        {
            if (size != curSize) { sb.Append("<size=").Append(F(size * 100f)).Append("%>"); curSize = size; curY = float.NaN; }
            sb.Append("<pos=").Append(NameArt.F((LineWidth / 2f + x) / size - g.Length / 2f)).Append("em>");
            if (y != curY) { sb.Append("<voffset=").Append(NameArt.F(y / size - GlyphMid(g))).Append("em>"); curY = y; }
            if (rotate != curRotate) { sb.Append(rotate == 0f ? "</rotate>" : $"<rotate={F(rotate)}>"); curRotate = rotate; }
            if (color != curColor) { sb.Append('<').Append(color).Append('>'); curColor = color; }
            sb.Append(g);
        }
        // 上下に同じだけ離れた透明な文字を置いて、行の真ん中を動かさない (NameArt.Builder と同じ)
        Put("■", "#0000", 1f, 0.5f - LineWidth / 2f, PadReach, 0f);
        foreach (var (g, c, size, x, y, rotate) in CannonParts)
            Put(g, Paint(c), size, left ? -x : x, y, left ? -rotate : rotate);
        Put("■", "#0000", 1f, LineWidth / 2f - 0.5f, -PadReach, curRotate); // 見えないので回転は戻さなくてよい
        return sb.ToString();
    }

    /// <summary>文字の形の真ん中の高さ (下の線から。ゲームの日本語フォント Noto Sans JP で測った値)</summary>
    private static float GlyphMid(string g) => g switch
    {
        "▂" => 0.005f, "▃" => 0.07f, "▄" => 0.13f, "▲" => 0.42f,
        _ => 0.38f,
    };

    /// <summary>
    /// ビームの出口の爆発。文字を重ねて描き、描き終わったら書き始めの位置へ戻す (後ろのビームの位置を変えない)。
    /// 縦の位置は、ビームの行 (5000%) の━の高さにそろえる
    /// </summary>
    public static string Burst()
    {
        var parts = new (string g, string c, int size)[]
        {
            ("●", "#7fdfff", 1400),
        };
        var sb = new StringBuilder();
        float cursor = 0f; // 100 = 100% の全角 1 文字
        foreach (var (g, c, size) in parts)
        {
            var start = -size / 2f;
            var v = (2070f - 0.4f * size) / 5000f;
            sb.Append("<voffset=").Append(F(v)).Append("em><size=").Append(size).Append("%>")
              .Append("<space=").Append(F((start - cursor) / size)).Append("em>")
              .Append("<color=").Append(c).Append('>').Append(g).Append("</color></size></voffset>");
            cursor = start + size;
        }
        sb.Append("<size=100%><space=").Append(F(-cursor / 100f)).Append("em></size>");
        return sb.ToString();
    }

    private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
