using System.Globalization;
using System.Text;
using UnityEngine;

namespace TownOfHostZero.Modules;

/// <summary>
/// 名前の文字で描く絵 (TOH_Zero)。全員の画面に出せる数少ないやり方なので、役職の演出で使う。
/// ・Builder: 文字を 1 つずつ好きな位置・大きさ・回転・色で置いて、1 行の絵にする
///   座標の単位は名前の文字 1 文字の大きさ (em)。x は体の真ん中が 0 (右が +)、y は名前の高さが 0 (上が +)。体の真ん中は約 Body
///   行の上下に同じだけ離れた透明な文字を置くので、名前の真ん中 (= 頭の上) は動かない (執行官の銃・ゼウスの稲妻と同じ)
/// ・Decorate: 名前の上に絵の行を重ねる (名前はそのまま残す)。Utils.NotifyRoles・ホストの画面の名前から呼ぶ
/// 名前は 1000 バイトより十分小さくする (絵は 650 バイトくらいまで)
/// </summary>
public static class NameArt
{
    /// <summary>体の真ん中の高さ (名前の高さが 0)</summary>
    public const float Body = -3.6f;
    private const float LineWidth = 13f, PadReach = 10f, PadSize = 0.5f, GlyphMidY = 0.33f;

    public sealed class Builder
    {
        private readonly StringBuilder sb = new();
        private float curSize = -1f, curRot;
        private string curColor, curMono;
        private bool started;
        private readonly float lineWidth, padReach;

        /// <summary>lineWidth: 絵の横の幅 (真ん中が x = 0)・padReach: 上下の透明な文字の高さ (絵がはみ出さない大きさにする)</summary>
        public Builder(float lineWidth = LineWidth, float padReach = PadReach)
        {
            this.lineWidth = lineWidth;
            this.padReach = padReach;
        }

        /// <summary>文字を 1 つ置く。x・y は文字の真ん中</summary>
        public Builder Put(string glyph, string color, float size, float x, float y, float rotate = 0f)
        {
            if (!started) Pad(0f, padReach);
            Emit(glyph, color, size, lineWidth / 2f + x - size / 2f, y, rotate, "0.001");
            return this;
        }

        public string Build()
        {
            if (!started) Pad(0f, padReach);
            Pad(lineWidth - PadSize, -padReach);
            return sb.ToString();
        }

        private void Pad(float left, float y)
        {
            started = true;
            Emit("■", "#0000", PadSize, left, y, 0f, "1");
        }

        private void Emit(string glyph, string color, float size, float left, float y, float rotate, string mono)
        {
            // 文字は置いた位置から大きさの半分だけ右に出る (幅はほぼ 0 にして、次の文字の位置に響かないようにする)
            if (size != curSize) { sb.Append("<size=").Append(F(size * 100f)).Append("%>"); curSize = size; }
            if (mono != curMono) { sb.Append("<mspace=").Append(mono).Append("em>"); curMono = mono; }
            rotate = Mathf.Round(rotate); // 回転は 1 度単位で十分 (名前を短くする)
            sb.Append("<pos=").Append(F(left / size)).Append("em>");
            sb.Append("<voffset=").Append(F((y - GlyphMidY * size) / size)).Append("em>");
            if (rotate != curRot) { sb.Append(rotate == 0f ? "</rotate>" : $"<rotate={F(rotate)}>"); curRot = rotate; }
            if (color != curColor) { sb.Append('<').Append(color).Append('>'); curColor = color; }
            sb.Append(glyph);
        }
    }

    public static string F(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    // ===== 名前の高さを測る =====
    // 名前は上下の真ん中でそろうので、名前のほかに行 (役職名・下の文字・最後の空の行など) があると、一番上の行に付けた絵が上がる。
    // 名前の文字と同じ設定の文字 (見えない) で、実際の高さを測って、上がった分 (em) を返す
    private static TMPro.TextMeshPro measurer;
    private static readonly System.Collections.Generic.Dictionary<string, float> measured = new();
    private static float emUnit = -1f, oneLine = -1f;

    /// <summary>name の行が、名前 1 行だけの時より絵を上げる量 (名前の文字の em)。測れない時は -1</summary>
    public static float MeasureExtraDrop(string name)
    {
        try
        {
            if (measured.TryGetValue(name, out var cached)) return cached;
            if (!EnsureMeasurer()) return -1f;
            var h = measurer.GetPreferredValues(name).y;
            var drop = Mathf.Max(0f, (h - oneLine) / 2f / emUnit);
            if (measured.Count > 300) measured.Clear();
            measured[name] = drop;
            return drop;
        }
        catch (System.Exception ex) { Logger.Swallowed(ex); return -1f; }
    }

    private static bool EnsureMeasurer()
    {
        if (measurer != null && emUnit > 0f) return true;
        var src = PlayerControl.LocalPlayer?.cosmetics?.nameText;
        if (src == null) return false;
        var go = Object.Instantiate(src.gameObject);
        go.name = "ZeroNameMeasurer";
        Object.DontDestroyOnLoad(go);
        go.transform.position = new Vector3(9999f, 9999f, 0f);
        measurer = go.GetComponent<TMPro.TextMeshPro>();
        measurer.enabled = true;
        var r = go.GetComponent<MeshRenderer>();
        if (r != null) r.enabled = false;
        oneLine = measurer.GetPreferredValues("Ag").y;
        // line-height=1em の改行で 1 行増やすと、ちょうど 1 em 高くなる
        emUnit = measurer.GetPreferredValues("Ag<line-height=1em>\n</line-height>Ag").y - oneLine;
        if (emUnit <= 0.0001f) { Object.Destroy(go); measurer = null; emUnit = -1f; return false; }
        Logger.Info($"名前の高さを測る準備: 1 行 {oneLine:0.###}・1em {emUnit:0.###}", nameof(NameArt));
        return true;
    }

    /// <summary>target が今、全員に見える絵 (執行官の銃・シールド) を出しているか</summary>
    public static bool HasArt(PlayerControl target)
        => target != null && (Roles.Crewmate.Enforcer.IsGunShown(target) || Roles.Crewmate.ShieldMaster.IsShieldShown(target)
            || Roles.Neutral.Creature.IsClawShown(target) || Roles.Neutral.Creature.IsScratched(target));

    /// <summary>名前の上に重ねる絵 (役職ごと)。target の名前を seer が見る時</summary>
    public static string Decorate(PlayerControl seer, PlayerControl target, string name, bool isForMeeting)
    {
        if (isForMeeting || target == null) return name;
        name = Roles.Crewmate.Enforcer.WithGun(target, name, false);
        name = Roles.Crewmate.ShieldMaster.WithShield(target, name);
        name = Roles.Neutral.Creature.WithArt(target, name);
        var art = Roles.Neutral.NineTailedFox.FoxfireArt(seer, target);
        if (art != null) name = art + "<line-height=0>\n</line-height>" + name;
        return name;
    }
}
