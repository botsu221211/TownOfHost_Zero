using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using TMPro;
using UnityEngine;
using Mathf = TownOfHostZero.Modules.FastMath; // Unity の Mathf は遅いので (FastMath)
using V2 = System.Numerics.Vector2;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// 役職の発表の演出の共通部分 (TOH_Zero)。MOD を入れているホストの画面だけ。試合には影響しない。
/// ・Play: ホストの役職が合っていれば、舞台 (IntroStage) を作って毎フレーム step(経過秒) を呼ぶ
/// ・IntroStage: 画面の大きさ・役職名の位置・奥行き・揺れ (説明文は普通の発表と同じ画面の下のまま)
/// ・絵 (Texture) を作る関数
/// 発表の画面の子にするので、発表が消えると一緒に消える
/// </summary>
public static class IntroKit
{
    public static void Play(IntroCutscene intro, Func<CustomRoles, bool> isRole, string tag, Func<IntroStage, Action<float>> build)
    {
        try
        {
            if (intro == null || PlayerControl.LocalPlayer == null || !isRole(PlayerControl.LocalPlayer.GetCustomRole())) return;
            intro.StartCoroutine(Co(intro, tag, build).WrapToIl2Cpp());
        }
        catch (Exception ex) { Logger.Exception(ex, tag); }
    }

    private static IEnumerator Co(IntroCutscene intro, string tag, Func<IntroStage, Action<float>> build)
    {
        yield return new WaitForSeconds(0.05f);
        IntroStage stage = null;
        Action<float> step = null;
        var built = Time.realtimeSinceStartup;
        try
        {
            stage = IntroStage.Create(intro, "Zero" + tag);
            if (stage != null) step = build(stage);
        }
        catch (Exception ex) { Logger.Exception(ex, tag); }
        if (stage == null || step == null) yield break;
        Logger.Info($"{tag} の発表の演出を始めた", tag);
        Logger.Info($"{tag} の準備: {(Time.realtimeSinceStartup - built) * 1000f:0}ms", tag);
        var t0 = Time.time;
        while (intro != null && stage.Root != null)
        {
            try
            {
                var t = Time.time - t0;
                step(t);
            }
            catch (Exception ex) { Logger.Exception(ex, tag); yield break; }
            yield return null;
        }
    }

    /******** 絵 ********/
    /// <summary>白い絵。alpha(x, y) の x・y は -0.5 〜 0.5</summary>
    public static Texture2D Tex(int w, int h, Func<float, float, float> alpha) => IntroParts.Tex(w, h, alpha);
    public static Texture2D Solid() => IntroParts.Solid();
    /// <summary>ぼかした丸 (真ん中が濃い)</summary>
    public static Texture2D Soft() => Tex(64, 64, (x, y) => { var d = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y) * 2f); return d * d * (3f - 2f * d); });
    /// <summary>くっきりした丸 (縁だけ少しぼかす)</summary>
    public static Texture2D Disc() => Tex(64, 64, (x, y) => Mathf.Clamp01((0.5f - Mathf.Sqrt(x * x + y * y)) * 40f));
    /// <summary>細い輪 (半径 0.44)</summary>
    public static Texture2D Ring(float width = 0.012f) => Tex(256, 256, (x, y) => Mathf.Clamp01(1f - Mathf.Abs(Mathf.Sqrt(x * x + y * y) - 0.44f) / width));
    /// <summary>ぎざぎざの縦の線 (稲妻・裂け目)。上の真ん中から下の真ん中まで</summary>
    public static Texture2D Jagged(int seed, int tw, int th, float width, float glow, float spread = 0.32f)
    {
        var rng = new System.Random(seed);
        var pts = new List<V2> { new(tw / 2f, th - 2f), new(tw / 2f, 2f) };
        var s = tw * spread;
        for (var round = 0; round < 5; round++)
        {
            var next = new List<V2> { pts[0] };
            for (var i = 0; i < pts.Count - 1; i++)
            {
                var mid = (pts[i] + pts[i + 1]) / 2f;
                mid.X = Mathf.Clamp(mid.X + ((float)rng.NextDouble() * 2f - 1f) * s, width * 3f, tw - width * 3f);
                next.Add(mid);
                next.Add(pts[i + 1]);
            }
            pts = next;
            s *= 0.55f;
        }
        return Tex(tw, th, (x, y) =>
        {
            var p = new V2((x + 0.5f) * tw, (y + 0.5f) * th);
            var d = float.MaxValue;
            for (var i = 0; i < pts.Count - 1; i++) d = Mathf.Min(d, DistanceToSegment(p, pts[i], pts[i + 1]));
            return d < width ? 1f : 0.5f * Mathf.Exp(-(d - width) / glow);
        });
    }

    /// <summary>点 p と線分 ab の距離 (絵を作る時に何万回も呼ぶので、Unity の Vector2 ではなく C# の Vector2 で計算する)</summary>
    public static float DistanceToSegment(V2 p, V2 a, V2 b)
    {
        var ab = b - a;
        var t = Mathf.Clamp01(V2.Dot(p - a, ab) / Mathf.Max(ab.LengthSquared(), 0.0001f));
        return V2.Distance(p, a + ab * t);
    }

    public static float Ease(float x) => IntroParts.Ease(x);
    /// <summary>行き過ぎてから戻る (ばね)</summary>
    public static float Spring(float x)
    {
        x = Mathf.Clamp01(x);
        return 1f - Mathf.Cos(x * Mathf.PI * 2.5f) * Mathf.Exp(-x * 5f);
    }

    public static void KillSound(float volume)
    {
        if (PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.KillSfx != null)
            SoundManager.Instance.PlaySound(PlayerControl.LocalPlayer.KillSfx, false, volume);
    }
    public static void Clink(float volume) => IntroParts.PlayClink(volume);
}

/// <summary>演出の舞台。座標は発表の画面 (IntroCutscene) の中の座標</summary>
public sealed class IntroStage
{
    public IntroCutscene Intro;
    public Transform Tf;
    public GameObject Root;
    /// <summary>画面の幅・高さ</summary>
    public float W, H;
    /// <summary>画面の真ん中・役職名の真ん中</summary>
    public Vector3 C, Role;
    public Vector3 RootPos;
    /// <summary>背景の奥行き (これより手前に絵を重ねる)・役職名の奥行き</summary>
    public float BgZ, RoleZ;
    /// <summary>役職名の大きさの半分</summary>
    public float HalfW, HalfH;
    public int Layer;
    public readonly System.Random Rng = new();

    public static IntroStage Create(IntroCutscene intro, string name)
    {
        var cam = Camera.main;
        if (cam == null || intro.RoleText == null) return null;
        var tf = intro.transform;
        var scale = tf.lossyScale.y > 0.0001f ? tf.lossyScale.y : 1f;
        var rt = intro.RoleText.transform;
        intro.RoleText.ForceMeshUpdate();
        var s = new IntroStage
        {
            Intro = intro,
            Tf = tf,
            H = cam.orthographicSize * 2f / scale + 0.4f,
            C = tf.InverseTransformPoint(cam.transform.position),
            Role = tf.InverseTransformPoint(rt.TransformPoint(intro.RoleText.textBounds.center)),
            RoleZ = tf.InverseTransformPoint(rt.position).z,
            Layer = intro.RoleText.gameObject.layer,
            HalfW = intro.RoleText.textBounds.extents.x * rt.lossyScale.x / scale,
            HalfH = intro.RoleText.textBounds.extents.y * rt.lossyScale.y / scale,
        };
        s.W = s.H * cam.aspect + 0.4f;
        var black = tf.Find("FrontMost");
        s.BgZ = black != null ? black.localPosition.z - 1.5f : s.RoleZ + 2f;
        s.Root = new GameObject(name) { layer = s.Layer };
        s.Root.transform.SetParent(tf, false);
        s.RootPos = s.Root.transform.localPosition;
        if (intro.YouAreText != null) intro.YouAreText.gameObject.SetActive(false);
        return s;
    }

    public float R() => (float)Rng.NextDouble();

    /// <summary>板を置く。z は奥行き (小さいほど手前)</summary>
    public SpriteRenderer Quad(string name, Texture2D tex, float x, float y, float z, float w, float h)
        => IntroParts.Quad(Root, name, tex, x, y, z, w, h, Layer);
    /// <summary>画面いっぱいの背景</summary>
    public SpriteRenderer Backdrop(Color color, float dz = 0f)
    {
        var sr = Quad("Backdrop", IntroKit.Solid(), C.x, C.y, BgZ + dz, W, H);
        sr.color = color;
        return sr;
    }

    public static void Move(SpriteRenderer sr, float x, float y) => sr.transform.localPosition = new Vector3(x, y, sr.transform.localPosition.z);
    public static void Size(SpriteRenderer sr, float w, float h) => sr.transform.localScale = new Vector3(w, h * sr.sprite.texture.width / sr.sprite.texture.height, 1f);
    public static void Tint(SpriteRenderer sr, Color c, float a) => sr.color = new Color(c.r, c.g, c.b, a);

    /// <summary>役職名を写した文字 (色ずれ・影などに使う)</summary>
    public TextMeshPro CloneRole(string name, Color color)
    {
        var tmp = IntroParts.CloneText(Intro.RoleText, Root, name, Layer);
        tmp.text = Intro.RoleText.text;
        tmp.fontSize = Intro.RoleText.fontSize;
        tmp.fontStyle = Intro.RoleText.fontStyle;
        tmp.color = color;
        tmp.alpha = 0f;
        IntroParts.PlaceAt(tmp, Tf, Role.x, Role.y, RoleZ + 0.01f);
        return tmp;
    }

    /// <summary>揺れ (amount = 0〜1)</summary>
    public void Shake(float t, float amount) =>
        Root.transform.localPosition = RootPos + new Vector3(Mathf.Sin(t * 83f), Mathf.Cos(t * 67f), 0f) * 0.1f * amount;

}
