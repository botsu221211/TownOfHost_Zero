using System.Text;
using UnityEngine;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Roles.Crewmate;

/// <summary>
/// 執行官の銃の見た目。執行官の名前の上の行に銃の絵を足して描く (名前は体にくっついて動くので、歩いている間も出る)。
/// 構えている間だけ、向いている方 (右・左・上・下) へ向けて持つ。黒い艶消しの拳銃に金の線 1 本。
/// 上下は、最後に右を向いていたら体の右側、左を向いていたら左側 (左右を反転) に持つ。撃った時は銃口が一瞬光る。
/// 構える・しまう・向きを変える時だけ、全員に名前を送り直す (送る間隔は GunNameGap より空ける)。
/// コミュのカモフラージュ中は、名前と一緒に隠す (銃で誰だか分からないように)
/// </summary>
public sealed partial class Enforcer
{
    // 銃は、大きな文字を好きな位置に重ねて描く (升目には並べない)。1 行に、文字ごとに位置・大きさ・回転を決めて置き、
    // <pos> で書く位置を決めて重ねる。座標は体の真ん中から (右向き・単位は名前の文字 1 文字の幅 em)
    //   x: 右が +、y: 名前の行の下の線から上が +。同じ文字を少しずつずらして重ねると、継ぎ目の無い 1 枚の板になる
    private readonly struct Part
    {
        public readonly string Glyph, Color;
        public readonly float Size, X, Y, Step, Rotate;
        public readonly int Count;
        /// <param name="x">1 つ目の文字の真ん中</param>
        /// <param name="step">同じ文字を並べる間隔 (Count が 2 以上の時)</param>
        public Part(string glyph, string color, float size, float x, float y, int count = 1, float step = 0f, float rotate = 0f)
        { Glyph = glyph; Color = color; Size = size; X = x; Y = y; Count = count; Step = step; Rotate = rotate; }
    }
    // 色は短い書き方 (#RGB・透明は #RGBA)。見た目の包みは 1000 バイトまでなので短くする
    private const string Clear = "#0000";
    private const string Body = "#122", Edge = "#567", Gold = "#da3", Steel = "#bcc";
    /// <summary>黒い本体 (スライドとグリップ) に、上の縁の光・金の線・鋼の銃口・グリップに金のひし形</summary>
    private static readonly Part[] GunParts =
    {
        new("■", Body, 1.0f, 2.1f, 0.8f, rotate: -15f),          // グリップ (上)
        new("■", Body, 1.0f, 1.8f, 0.2f, rotate: -15f),          // グリップ (下。後ろへ傾く)
        new("（", Body, 0.7f, 2.85f, 0.75f, rotate: 90f),        // 引き金の囲い (U の形)
        new("■", Body, 0.95f, 1.58f, 1.4f, 11, 0.304f),          // スライド
        new("━", Gold, 0.6f, 2.7f, 1.2f, 4, 0.58f),             // 金の線
        new("━", Edge, 0.6f, 1.65f, 1.72f, 6, 0.58f),           // 上の縁の光
        new("◆", Gold, 0.35f, 1.95f, 0.5f),                     // グリップの金のひし形
        new("■", Steel, 0.45f, 5.1f, 1.42f),                    // 銃口
    };
    /// <summary>撃った時の銃口の光: 銃口の先に橙の大きな丸と白い芯</summary>
    private static readonly Part[] FlashParts =
    {
        new("●", "#f93", 1.0f, 5.75f, 1.42f),
        new("●", "#ffd", 0.55f, 5.6f, 1.42f),
    };
    private const float FlashTime = 0.2f;
    /// <summary>GunParts のスライドの番号・銃口より前 (銃口と光) の x</summary>
    private const int SlideIndex = 3;
    private const float MuzzleX = 5f;
    /// <summary>行の幅 (体の真ん中が行の真ん中に来るように、行の両端に透明な文字を置く)・文字の真ん中の高さ (文字の大きさの割合)</summary>
    private const float LineWidth = 13f, GlyphMidY = 0.33f, PadSize = 0.5f;
    /// <summary>
    /// 銃の行は名前の一番上の行にして、次の行と同じ高さに重ねる (行の高さ 0)。名前の文字の真ん中は、上の行の上と下の端の真ん中に来るので、
    /// 銃の行の上下に同じだけ離れた透明な文字を置き、どの人の画面でも (役職名の行や下の文字があっても) 銃の行がほぼ真ん中に来るようにする。
    /// GunDrop: 銃全体を下げる量 (名前の真ん中 → 手の高さ)。PadReach: 上下の透明な文字の離れ具合 (名前のほかの行より外に)
    /// </summary>
    private const float GunDrop = 3.3f, PadReach = 7f;
    /// <summary>左右向きだけ、さらに下げる量 (上下向きに比べて高すぎたので)</summary>
    private const float SideDrop = 0.7f;
    /// <summary>上下に向ける時に回す中心 (グリップを握る手のあたり)。上下向きの文字の幅 (ほぼ 0 にして、同じ位置に縦に重ねる)</summary>
    private static readonly Vector2 Hand = new(2f, 0.8f);
    private const float NoAdvance = 0.001f, VerticalStep = 0.62f;
    private enum GunDir { Right, Left, UpR, DownR, UpL, DownL }

    private static string GunSprite(GunDir dir, bool flash, float drop)
    {
        var sb = new StringBuilder();
        float curSize = -1f, curRot = 0f, curLeft = float.NaN, curY = float.NaN;
        string curColor = null, curMono = null;
        void Put(string glyph, string color, float size, float left, float y, int count, float cell, float rotate)
        {
            // 置く位置は <pos> で行の始めから決める (前の文字の幅に左右されない)。
            // 文字の幅は <mspace> で決めた幅にそろえる (文字ごとの幅の違いで、向きによって並びがずれないように)。
            // em はどれも今の文字の大きさが基準
            if (size != curSize) { sb.Append("<size=").Append(F(size * 100f)).Append("%>"); curSize = size; curLeft = curY = float.NaN; }
            var mono = cell == NoAdvance ? "0.001" : (cell / size).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            if (mono != curMono) { sb.Append("<mspace=").Append(mono).Append("em>"); curMono = mono; }
            // 上下向きは同じ x に縦に重ねるので、変わった時だけ書く (見た目の包みを小さくする)
            if (left != curLeft) { sb.Append("<pos=").Append(F(left / size)).Append("em>"); curLeft = left; }
            y -= drop;
            if (y != curY) { sb.Append("<voffset=").Append(F((y - GlyphMidY * size) / size)).Append("em>"); curY = y; }
            if (rotate != curRot) { sb.Append(rotate == 0f ? "</rotate>" : $"<rotate={F(rotate)}>"); curRot = rotate; }
            if (color != curColor) { sb.Append('<').Append(color).Append('>'); curColor = color; }
            for (var i = 0; i < count; i++) sb.Append(glyph);
        }
        var half = LineWidth / 2f;
        Put("■", Clear, PadSize, 0f, drop + PadReach, 1, PadSize, 0f); // 行の始まり (上の透明な文字)
        var parts = new System.Collections.Generic.List<Part>(GunParts);
        if (flash) parts.AddRange(FlashParts);
        foreach (var p in parts)
        {
            // <mspace> で幅を決めても、文字は幅の真ん中ではなく左に寄せて置かれる (文字の真ん中 ≒ 置いた位置 + 文字の大きさの半分)。
            // 右向きの見た目 (これが正しい) で実際に文字の真ん中が来る位置: 並べた文字ほど前 (右) にずれている
            var cell = p.Count > 1 ? p.Step : p.Size;
            float RealX(int i) => p.X + i * p.Step - cell / 2f + p.Size / 2f;
            if (dir is GunDir.Right or GunDir.Left)
            {
                var right = dir == GunDir.Right;
                var glyph = right ? p.Glyph : p.Glyph == "（" ? "）" : p.Glyph;
                // 左向きは、右向きの実際の見た目をそのまま左右反転する (一番左の文字 = 右向きの一番前の文字から並べる)
                var left = right ? half + p.X - cell / 2f : half - RealX(p.Count - 1) - p.Size / 2f;
                // 左向きでは、スライドが右向きより (大きさ - 間隔) だけ前に出るので、銃口と光も同じだけ前に出してくっつける
                if (!right && p.Count == 1 && p.X >= MuzzleX) left -= GunParts[SlideIndex].Size - GunParts[SlideIndex].Step;
                Put(glyph, p.Color, p.Size, left, p.Y - SideDrop, p.Count, cell, right ? p.Rotate : -p.Rotate);
                continue;
            }
            // 上下向きは、右向きの銃を手のあたりを中心に 90 度回す (上は左回り・下は右回り)。並べた文字は 1 つずつ置くので、
            // 見た目の包みが大きくなりすぎないよう、上の縁の光は省き、並べる間隔を広げて数を減らす
            if (p.Color == Edge) continue;
            var up = dir is GunDir.UpR or GunDir.UpL;
            var mirror = dir is GunDir.UpL or GunDir.DownL;
            var n = p.Count > 1 ? Mathf.CeilToInt((p.Count - 1) * p.Step / VerticalStep - 0.0001f) + 1 : 1;
            var step = n > 1 ? (p.Count - 1) * p.Step / (n - 1) : 0f;
            for (var i = 0; i < n; i++)
            {
                // 右向きの実際の見た目を回す。文字は置いた位置から大きさの半分だけ右に出るので、そのぶん左に置く。
                // 左側に持つ時は、文字の真ん中を左右反転する
                var d = new Vector2(RealX(0) + i * step, p.Y) - Hand;
                var r = up ? new Vector2(-d.y, d.x) : new Vector2(d.y, -d.x);
                var x = Hand.x + r.x;
                var rot = p.Rotate + (up ? 90f : -90f);
                var glyph = mirror && p.Glyph == "（" ? "）" : p.Glyph;
                Put(glyph, p.Color, p.Size, half + (mirror ? -x : x) - p.Size / 2f, Hand.y + r.y, 1, NoAdvance, mirror ? -rot : rot);
            }
        }
        Put("■", Clear, PadSize, LineWidth - PadSize, drop - PadReach, 1, PadSize, 0f); // 行の終わり (下の透明な文字)
        return sb.ToString();
    }

    private static string F(float v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>銃の絵 ([向き × 2 + 光っているか] と、下げる量 0.1 刻み)。使った時に作って覚えておく</summary>
    private static readonly System.Collections.Generic.Dictionary<(int key, int drop10), string> GunSprites = new();
    private static string GetGunSprite(int key, float extraDrop)
    {
        var drop10 = Mathf.RoundToInt(extraDrop * 10f);
        if (!GunSprites.TryGetValue((key, drop10), out var s))
            GunSprites[(key, drop10)] = s = GunSprite((GunDir)(key / 2), key % 2 == 1, GunDrop + drop10 / 10f);
        return s;
    }
    /// <summary>名前の 1 行の高さ (名前の文字 1 文字の大きさの何倍か)・名前の文字の大きさ (本編の決まり)</summary>
    private const float LineEm = 1.25f, NameFontSize = 2.25f;
    private static readonly System.Text.RegularExpressions.Regex LeadingSize = new(@"^<size=([\d.]+)(%?)>");
    /// <summary>
    /// 名前は上下の真ん中で揃うので、名前の行のほかに行 (役職名・使い方の文字・最後の空の行など) があると、全体が上がり、
    /// 一番上の行に付けた銃も上がる。名前 1 行だけの時と同じ所に来るように、ほかの行の高さの半分だけ銃を下げる
    /// (自分の画面では役職名や使い方が出るので、銃がとても上に見えていた。報告 2026-12-15)
    /// </summary>
    internal static float ExtraDrop(string name)
    {
        // 実際の名前の文字で高さを測る (行の数え方の見込みがずれると、ゲストの画面で絵がとても上に出ていた。報告 2026-12-16)
        var measured = Modules.NameArt.MeasureExtraDrop(name);
        if (measured >= 0f) return measured;
        var total = 0f;
        foreach (var raw in name.Replace("\r", "").Split('\n'))
        {
            var m = LeadingSize.Match(raw);
            if (!m.Success) { total += 1f; continue; }
            var v = float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            total += m.Groups[2].Value == "%" ? v / 100f : v / NameFontSize;
        }
        return Mathf.Max(0f, (total - 1f) * LineEm / 2f);
    }
    private const float GunNameGap = 0.15f;

    private GunDir gunDir = GunDir.Right;
    /// <summary>最後に名前で送った見た目 (-1 = しまっている・-2 = まだ送っていない)</summary>
    private int sentGunKey = -2;
    private float gunNameAt, flashUntil;
    /// <summary>最後に向いた横の向き (上下に持つ時の、銃を持つ側)</summary>
    private bool sideRight = true;
    private bool Flashing => Time.time < flashUntil;

    private bool GunVisible => drawn && Player != null && Player.IsAlive()
        && !(Utils.IsActive(SystemTypes.Comms) && Options.CommsCamouflage.GetBool());

    /// <summary>
    /// target の名前に銃の絵を足す (Utils.NotifyRoles と、ホストの画面の名前 FixedUpdatePatch から呼ぶ)。
    /// 銃の行を一番上にして、行の高さ 0 で次の行 (役職名か名前) に重ねる
    /// </summary>
    public static bool IsGunShown(PlayerControl target) => target?.GetRoleClass() is Enforcer e && e.GunVisible;
    public static string WithGun(PlayerControl target, string name, bool isForMeeting)
    {
        if (isForMeeting || target == null || target.GetRoleClass() is not Enforcer e || !e.GunVisible) return name;
        return GetGunSprite((int)e.gunDir * 2 + (e.Flashing ? 1 : 0), ExtraDrop(name)) + "<line-height=0>\n</line-height>" + name;
    }

    /// <summary>OnFixedUpdate から (ホスト・タスク中)。見た目が変わったら、全員の画面の名前を送り直す</summary>
    private void TickGun(float now)
    {
        // 向き。斜めの境目で横と縦が行ったり来たりしないよう、今と違う軸は 1.3 倍大きくなってから持ち替える
        var ax = Mathf.Abs(facing.x);
        var ay = Mathf.Abs(facing.y);
        if (ax > 0.2f) sideRight = facing.x > 0f;
        var vertical = gunDir is not (GunDir.Right or GunDir.Left);
        if (vertical ? ax > ay * 1.3f : ay > ax * 1.3f) vertical = !vertical;
        gunDir = !vertical ? (sideRight ? GunDir.Right : GunDir.Left)
            : facing.y > 0f ? (sideRight ? GunDir.UpR : GunDir.UpL)
            : (sideRight ? GunDir.DownR : GunDir.DownL);
        var key = GunVisible ? (int)gunDir * 2 + (Flashing ? 1 : 0) : -1;
        if (key == sentGunKey || now - gunNameAt < GunNameGap) return;
        sentGunKey = key;
        gunNameAt = now;
        // 全員の画面の、執行官の名前だけ作り直す (ForceLoop + SpecifyTarget。全員分を作り直すと重い)
        Utils.NotifyRoles(ForceLoop: true, SpecifyTarget: Player);
    }

    /// <summary>撃った時: 銃口を光らせる (すぐ送る)</summary>
    private void MuzzleFlash()
    {
        if (!GunVisible) return;
        flashUntil = Time.time + FlashTime;
        gunNameAt = -1f;
    }

    /// <summary>会議の後は名前が作り直されるので、次の TickGun で必ず送り直す</summary>
    private void ForgetGun() => sentGunKey = -2;
}
