using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace TownOfHostY.Modules;

/// <summary>
/// 波動砲の砲台の絵 (SuperNewRoles の波動砲に寄せる)。ダミー (CustomNetObject) の名前の文字で描く。
/// タイヤ 3 つ・台形の車体・四角の砲塔 (撃つ方に出っ張り)・ハッチだけのシンプルな形。車体は撃つ人の体の色 (明るい面を 1 つ入れる)。
/// ほかに、ビームの出口に水色の丸を名前の文字で描く
/// </summary>
public static class WaveCannonArt
{
    private const string Clear = "#00000000";

    private static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

    /// <summary>右向き (砲身が右) の砲台。left なら左右を反転する</summary>
    public static string Cannon(Color body, bool left)
    {
        string B = Hex(body), D = Hex(Color.Lerp(body, Color.black, 0.35f));
        const string G = "#d0d6de", T = "#1e1e1e";
        // 1 行 = (文字, 色, 大きさ%, 持ち上げ em) の並び。行ごとに真ん中ぞろえなので、左右で形が違う行は反対側に透明な文字を置いてつり合わせる。
        // 本家の比率に近づける: 砲塔の幅を 1 として、車体の上の辺 1.25・下の辺 1.75。大きさは 200% にそろえる (大きさを混ぜると行の位置がずれた)
        var rows = new List<(string g, string c, int size, float up)[]>
        {
            // ハッチ: 砲塔の左上から、左へ傾いて立ち上がる細いふた (◥◣ で「＼」の形。上の段ほど左)
            new[] { ("◥", D, 200, 0f), ("◣", D, 200, 0f), ("■", Clear, 200, 0f), ("■", Clear, 200, 0f), ("■", Clear, 200, 0f), ("■", Clear, 200, 0f) },
            new[] { ("◥", D, 200, 0f), ("◣", D, 200, 0f), ("■", Clear, 200, 0f), ("■", Clear, 200, 0f) },
            // 砲塔 (4 マス × 2 段)。上の段の下の端 = 砲塔の高さの真ん中に、撃つ方の短い出っ張り
            new[] { ("■", Clear, 150, 0f), ("■", B, 200, 0f), ("■", B, 200, 0f), ("■", B, 200, 0f), ("■", B, 200, 0f), ("■", G, 150, 0f) },
            new[] { ("■", B, 200, 0f), ("■", B, 200, 0f), ("■", B, 200, 0f), ("■", B, 200, 0f) },
            // 車体: 上の辺 5 マス・下の辺 7 マスの台形と、その下のまっすぐな段
            new[] { ("◢", B, 200, 0f), ("■", B, 200, 0f), ("■", B, 200, 0f), ("■", B, 200, 0f), ("■", B, 200, 0f), ("■", B, 200, 0f), ("◣", B, 200, 0f) },
            new[] { ("■", B, 200, 0f), ("■", B, 200, 0f), ("■", B, 200, 0f), ("■", B, 200, 0f), ("■", B, 200, 0f), ("■", B, 200, 0f), ("■", B, 200, 0f) },
            // タイヤ 3 つ (大きいので、行の間が狭いぶん下へ下げる)
            new[] { ("●", T, 400, -0.25f), ("●", T, 400, -0.25f), ("●", T, 400, -0.25f) },
        };
        // 文字どうしを少し重ねて、縁どりのすき間を消し、1 枚の板に見えるようにする
        var sb = new StringBuilder("<line-height=118%><cspace=-0.2em>");
        for (var i = 0; i < rows.Count; i++)
        {
            IEnumerable<(string g, string c, int size, float up)> row = rows[i];
            if (left) row = row.Reverse().Select(x => (Mirror(x.g), x.c, x.size, x.up));
            string lastColor = null;
            var lastSize = 0;
            foreach (var (g, c, size, up) in row)
            {
                // 閉じタグは書かない (次のタグで上書きされる)。見た目の包みは 1000 バイトまでなので短くする
                if (size != lastSize) { sb.Append("<size=").Append(size).Append("%>"); lastSize = size; }
                if (c != lastColor) { sb.Append("<color=").Append(c).Append('>'); lastColor = c; }
                if (up != 0f) sb.Append("<voffset=").Append(F(up)).Append("em>").Append(g).Append("</voffset>");
                else sb.Append(g);
            }
            if (i + 1 < rows.Count) sb.Append('\n');
        }
        return sb.Append("</cspace></line-height>").ToString();
    }

    private static string Mirror(string g) => g switch
    {
        "◢" => "◣", "◣" => "◢", "◤" => "◥", "◥" => "◤",
        _ => g,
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
