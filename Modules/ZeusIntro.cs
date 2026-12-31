using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using TMPro;
using UnityEngine;
using Mathf = TownOfHostZero.Modules.FastMath; // Unity の Mathf は遅いので (FastMath)
using V2 = System.Numerics.Vector2;

using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Modules.IntroParts;

namespace TownOfHostZero.Modules;

/// <summary>
/// ゼウスを引いたホストの役職の発表の演出 (TOH_Zero)。MOD を入れているホストの画面だけ。試合には影響しない。
/// 嵐の夜空に、役職名へ雷が落ちる:
///   0.0 秒  暗い夜空。上の方に厚い雲がゆっくり流れる
///   0.3 秒  雲の中がところどころ光る (遠くの雷)
///   1.1 秒  空から役職名へ稲妻が落ちる。画面が白く光って揺れ、雷の音。稲妻は 2 回またたいて消える
///           役職名の後ろに金の光と細い光の輪が広がり、しばらく小さな火花が役職名のまわりで走る
/// 三連雷 (10 回に 1 回): 左右に 1 本ずつ落ちてから、最後に役職名へ落ちる
/// 絵は全部ここで作る (画像ファイルは使わない)。発表の画面の子にするので、発表が消えると一緒に消える
/// </summary>
public static class ZeusIntro
{
    private const float SkyIn = 0.4f, FlickerFrom = 0.3f, TextIn = 0.25f;
    private const float StrikeAt = 1.1f, SideGap = 0.22f, BoltLife = 0.55f, FlashFade = 0.35f, ShakeTime = 0.35f;
    private const float HaloTime = 0.6f, SparkUntil = 2.4f;
    private const float TripleChance = 0.1f;
    private const int CloudCount = 9, SparkCount = 4;
    private static readonly Color BoltColor = new(0.85f, 0.92f, 1f), GoldGlow = new(1f, 0.82f, 0.35f);

    /// <summary>発表 (IntroCutscene.ShowRole の前) から呼ぶ。ホストがゼウスの時だけ演出を始める</summary>
    public static void TryPlay(IntroCutscene intro)
    {
        try
        {
            if (intro == null || PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.GetCustomRole() != CustomRoles.Zeus) return;
            intro.StartCoroutine(Co(intro).WrapToIl2Cpp());
        }
        catch (Exception ex) { Logger.Exception(ex, nameof(ZeusIntro)); }
    }

    private static IEnumerator Co(IntroCutscene intro)
    {
        yield return new WaitForSeconds(0.05f);
        Parts parts = null;
        var built = Time.realtimeSinceStartup;
        try { parts = Build(intro); }
        catch (Exception ex) { Logger.Exception(ex, nameof(ZeusIntro)); }
        if (parts == null) yield break;
        Logger.Info($"ゼウスの発表の演出を始めた (三連雷={parts.Bolts.Count > 1}・準備 {(Time.realtimeSinceStartup - built) * 1000f:0}ms)", nameof(ZeusIntro));
        var t0 = Time.time;
        var struck = 0;
        while (intro != null && parts.Root != null)
        {
            try { Step(parts, Time.time - t0, ref struck); }
            catch (Exception ex) { Logger.Exception(ex, nameof(ZeusIntro)); yield break; }
            yield return null;
        }
    }

    private sealed class Bolt
    {
        public SpriteRenderer Sr;
        public float At;
    }
    private sealed class Cloud
    {
        public SpriteRenderer Sr;
        public Vector3 Base;
        public float Speed, Shade, FlashAt;
    }
    private sealed class Spark
    {
        public SpriteRenderer Sr;
        public float Next;
    }

    private sealed class Parts
    {
        public GameObject Root;
        public float W, H;
        public Vector3 RootPos, Target, Center;
        public float BoxW, BoxH;
        public SpriteRenderer Night, Glow, Halo, Flash;
        public readonly List<Bolt> Bolts = new();
        public readonly List<Cloud> Clouds = new();
        public readonly List<Spark> Sparks = new();
        public Texture2D[] SparkTex;
        public IntroCutscene Intro;
        public System.Random Rng;
    }

    private static Parts Build(IntroCutscene intro)
    {
        var cam = Camera.main;
        if (cam == null || intro.RoleText == null) return null;
        var tf = intro.transform;
        var scale = tf.lossyScale.y > 0.0001f ? tf.lossyScale.y : 1f;
        var h = cam.orthographicSize * 2f / scale + 0.4f;
        var w = h * cam.aspect + 0.4f;
        var c = tf.InverseTransformPoint(cam.transform.position);
        var rt = intro.RoleText.transform;
        intro.RoleText.ForceMeshUpdate();
        var rp = tf.InverseTransformPoint(rt.TransformPoint(intro.RoleText.textBounds.center));
        var rz = tf.InverseTransformPoint(rt.position).z;
        var layer = intro.RoleText.gameObject.layer;
        var black = tf.Find("FrontMost");
        var z = black != null ? black.localPosition.z - 1.5f : rz + 2f;
        var halfH = intro.RoleText.textBounds.extents.y * rt.lossyScale.y / scale;
        var halfW = intro.RoleText.textBounds.extents.x * rt.lossyScale.x / scale;

        var root = new GameObject("ZeroZeusIntro") { layer = layer };
        root.transform.SetParent(tf, false);
        var p = new Parts
        {
            Root = root, W = w, H = h, RootPos = root.transform.localPosition,
            Target = new Vector3(rp.x, rp.y, rz), Center = new Vector3(c.x, c.y, z),
            BoxW = halfW * 2f, BoxH = halfH * 2f, Rng = new System.Random(),
        };

        // 夜空 (紺。落雷の直後だけ明るくなる)
        p.Night = Quad(root, "Night", Tex(4, 64, (_, y) => 1f), c.x, c.y, z, w, h, layer);
        // 雲: ぼかした丸を横長にして、上の方に重ねる
        var puff = Tex(64, 64, (x, y) => { var d = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y) * 2f); return d * d * (3f - 2f * d); });
        for (var i = 0; i < CloudCount; i++)
        {
            var cx = c.x - w * 0.55f + w * 1.1f * (i + (float)p.Rng.NextDouble() * 0.6f) / CloudCount;
            var cy = c.y + h * (0.28f + 0.2f * (float)p.Rng.NextDouble());
            var cw = w * (0.35f + 0.2f * (float)p.Rng.NextDouble());
            var sr = Quad(root, "Cloud", puff, cx, cy, z - 0.01f - i * 0.001f, cw, cw * 0.38f, layer);
            p.Clouds.Add(new Cloud
            {
                Sr = sr, Base = sr.transform.localPosition, Speed = 0.02f + 0.03f * (float)p.Rng.NextDouble(),
                Shade = 0.16f + 0.1f * (float)p.Rng.NextDouble(), FlashAt = -10f,
            });
        }
        // 稲妻: 空の上の端から役職名まで。三連雷なら左右に 1 本ずつ (地面 = 役職名の高さ) 先に落とす
        var top = c.y + h * 0.5f;
        void AddBolt(float x, float bottom, float at, int seed)
        {
            var len = top - bottom;
            var sr = Quad(root, "Bolt", BoltTexture(seed), x, bottom + len / 2f, z - 0.05f, len * 0.22f, len, layer);
            p.Bolts.Add(new Bolt { Sr = sr, At = at });
        }
        if (p.Rng.NextDouble() < TripleChance)
        {
            AddBolt(rp.x - w * 0.3f, rp.y - h * 0.15f, StrikeAt - SideGap * 2f, p.Rng.Next());
            AddBolt(rp.x + w * 0.28f, rp.y - h * 0.2f, StrikeAt - SideGap, p.Rng.Next());
        }
        AddBolt(rp.x, rp.y, StrikeAt, p.Rng.Next());

        // 役職名の後ろの金の光・光の輪
        var dot = Tex(32, 32, (x, y) => { var d = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y) * 2f); return d * d; });
        p.Glow = Quad(root, "Glow", dot, rp.x, rp.y, z - 0.06f, p.BoxW * 1.9f + h * 0.1f, p.BoxH * 3f + h * 0.08f, layer);
        p.Halo = Quad(root, "Halo", Tex(256, 256, (x, y) =>
        {
            var r = Mathf.Sqrt(x * x + y * y);
            return Mathf.Clamp01(1f - Mathf.Abs(r - 0.44f) / 0.012f);
        }), rp.x, rp.y, z - 0.07f, 1f, 1f, layer);
        // 火花: 小さな稲妻を役職名のまわりに出したり消したりする
        p.SparkTex = new[] { SparkTexture(p.Rng.Next()), SparkTexture(p.Rng.Next()), SparkTexture(p.Rng.Next()) };
        for (var i = 0; i < SparkCount; i++)
            p.Sparks.Add(new Spark { Sr = Quad(root, "Spark", p.SparkTex[i % p.SparkTex.Length], rp.x, rp.y, rz - 0.2f, h * 0.05f, h * 0.12f, layer), Next = StrikeAt + 0.1f * i });
        p.Flash = Quad(root, "Flash", Solid(), c.x, c.y, rz - 0.5f, w, h, layer);

        if (intro.YouAreText != null) intro.YouAreText.gameObject.SetActive(false);
        p.Intro = intro;
        var src = intro.RoleBlurbText != null ? intro.RoleBlurbText : intro.RoleText;
        return p;
    }

    /// <summary>稲妻の絵 (縦長)。上の真ん中から下の真ん中まで、ぎざぎざに折れながら下りる。途中から細い枝が 2 本出る</summary>
    private static Texture2D BoltTexture(int seed)
    {
        const int tw = 96, th = 512;
        var rng = new System.Random(seed);
        var lines = new List<(V2 a, V2 b, float width)>();
        // 本線: 中点をずらして折れ目を作る (座標はピクセル)
        var pts = new List<V2> { new(tw / 2f, th - 2f), new(tw / 2f, 2f) };
        var spread = tw * 0.32f;
        for (var round = 0; round < 5; round++)
        {
            var next = new List<V2> { pts[0] };
            for (var i = 0; i < pts.Count - 1; i++)
            {
                var mid = (pts[i] + pts[i + 1]) / 2f;
                mid.X = Mathf.Clamp(mid.X + ((float)rng.NextDouble() * 2f - 1f) * spread, 8f, tw - 8f);
                next.Add(mid);
                next.Add(pts[i + 1]);
            }
            pts = next;
            spread *= 0.55f;
        }
        for (var i = 0; i < pts.Count - 1; i++) lines.Add((pts[i], pts[i + 1], 2.2f));
        // 枝
        for (var b = 0; b < 2; b++)
        {
            var from = pts[pts.Count / 4 + rng.Next(pts.Count / 2)];
            var dir = V2.Normalize(new V2(rng.Next(2) == 0 ? -1f : 1f, -1.6f));
            var cur = from;
            for (var s = 0; s < 4; s++)
            {
                var nxt = cur + (dir * 22f) + new V2(((float)rng.NextDouble() - 0.5f) * 14f, 0f);
                nxt.X = Mathf.Clamp(nxt.X, 4f, tw - 4f);
                lines.Add((cur, nxt, 1.1f));
                cur = nxt;
            }
        }
        return Tex(tw, th, (x, y) =>
        {
            var px = new V2((x + 0.5f) * tw, (y + 0.5f) * th);
            var best = 0f;
            foreach (var (a, b2, width) in lines)
            {
                var d = DistanceToSegment(px, a, b2);
                var v = d < width ? 1f : 0.5f * Mathf.Exp(-(d - width) / 5f) * (width / 2.2f);
                if (v > best) best = v;
            }
            return best;
        });
    }

    /// <summary>火花の小さな稲妻 (縦長・3 回折れる)</summary>
    private static Texture2D SparkTexture(int seed)
    {
        const int tw = 24, th = 64;
        var rng = new System.Random(seed);
        var pts = new V2[5];
        for (var i = 0; i < pts.Length; i++)
            pts[i] = new V2(tw / 2f + (i == 0 || i == pts.Length - 1 ? 0f : ((float)rng.NextDouble() - 0.5f) * tw * 0.7f), th - 2f - (th - 4f) * i / (pts.Length - 1));
        return Tex(tw, th, (x, y) =>
        {
            var px = new V2((x + 0.5f) * tw, (y + 0.5f) * th);
            var d = float.MaxValue;
            for (var i = 0; i < pts.Length - 1; i++) d = Mathf.Min(d, DistanceToSegment(px, pts[i], pts[i + 1]));
            return d < 1.3f ? 1f : 0.45f * Mathf.Exp(-(d - 1.3f) / 2.5f);
        });
    }

    private static float DistanceToSegment(V2 p, V2 a, V2 b) => IntroKit.DistanceToSegment(p, a, b);

    /// <summary>稲妻の明るさ: 落ちた瞬間に光り、一度消えてもう一度またたいてから消える</summary>
    private static float BoltAlpha(float s)
    {
        if (s < 0f || s > BoltLife) return 0f;
        if (s < 0.06f) return 1f;
        if (s < 0.1f) return 0.15f;
        if (s < 0.16f) return 0.95f;
        return 0.9f * (1f - (s - 0.16f) / (BoltLife - 0.16f));
    }

    private static void Step(Parts p, float t, ref int struck)
    {
        var sky = Ease(t / SkyIn);
        // 夜空: 落雷の直後だけ少し明るい
        var lastStrike = float.NegativeInfinity;
        foreach (var b in p.Bolts) if (t >= b.At) lastStrike = Mathf.Max(lastStrike, b.At);
        var since = t - lastStrike;
        var lit = since >= 0f && since < 0.5f ? 0.12f * (1f - since / 0.5f) : 0f;
        p.Night.color = new Color(0.02f + lit, 0.03f + lit, 0.07f + lit * 1.2f, 1f);

        // 雲: ゆっくり横に流れ、ときどき中が光る
        foreach (var cl in p.Clouds)
        {
            cl.Sr.transform.localPosition = cl.Base + new Vector3(Mathf.Sin(t * cl.Speed * 6f) * p.W * 0.02f + t * cl.Speed * p.W * 0.05f, 0f, 0f);
            if (t > FlickerFrom && t < StrikeAt + 1.5f && cl.FlashAt + 0.4f < t && p.Rng.NextDouble() < 0.012) cl.FlashAt = t;
            var f = t - cl.FlashAt;
            var flicker = f >= 0f && f < 0.18f ? (f < 0.05f || (f > 0.09f && f < 0.13f) ? 0.55f : 0.15f) : 0f;
            var shade = cl.Shade + flicker + lit;
            cl.Sr.color = new Color(shade * 0.9f, shade * 0.95f, shade * 1.15f + 0.03f, 0.9f * sky);
        }

        // 稲妻
        for (var i = 0; i < p.Bolts.Count; i++)
        {
            var b = p.Bolts[i];
            var s = t - b.At;
            var a = BoltAlpha(s);
            b.Sr.color = new Color(BoltColor.r, BoltColor.g, BoltColor.b, a);
            if (s >= 0f && struck <= i)
            {
                struck = i + 1;
                var main = i == p.Bolts.Count - 1;
                if (PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.KillSfx != null)
                    SoundManager.Instance.PlaySound(PlayerControl.LocalPlayer.KillSfx, false, main ? 1f : 0.55f);
                if (main) PlayClink(0.5f);
            }
        }

        // 白い光と揺れ (どの稲妻でも。役職名へ落ちたのがいちばん強い)
        var mainAt = p.Bolts[^1].At;
        var strength = lastStrike >= mainAt ? 1f : 0.5f;
        p.Flash.color = new Color(0.92f, 0.96f, 1f, since >= 0f ? 0.7f * strength * (1f - Mathf.Clamp01(since / FlashFade)) : 0f);
        var shake = since >= 0f ? strength * (1f - Mathf.Clamp01(since / ShakeTime)) : 0f;
        p.Root.transform.localPosition = p.RootPos + new Vector3(Mathf.Sin(t * 83f), Mathf.Cos(t * 67f), 0f) * 0.1f * shake;

        // 役職名に落ちた後: 金の光・広がる光の輪・火花
        var after = t - mainAt;
        var gk = after < 0f ? 0f : Ease(after / 0.3f);
        p.Glow.color = new Color(GoldGlow.r, GoldGlow.g, GoldGlow.b, 0.45f * gk * (0.85f + 0.15f * Mathf.Sin(t * 5f)));
        var hk = after < 0f ? 0f : Mathf.Clamp01(after / HaloTime);
        var hs = Mathf.Max(p.BoxW, p.BoxH) * Mathf.Lerp(0.6f, 1.6f, Ease(hk));
        p.Halo.transform.localScale = new Vector3(hs, hs, 1f);
        p.Halo.color = new Color(1f, 0.95f, 0.75f, after < 0f ? 0f : 0.85f * (1f - hk) + 0.25f * hk);
        foreach (var sp in p.Sparks)
        {
            if (after < 0f || t > SparkUntil) { sp.Sr.color = Color.clear; continue; }
            if (t >= sp.Next)
            {
                // 役職名の縁のどこかへ移して、少し回す
                var ang = (float)p.Rng.NextDouble() * Mathf.PI * 2f;
                sp.Sr.transform.localPosition = new Vector3(
                    p.Target.x + Mathf.Cos(ang) * (p.BoxW * 0.5f + p.H * 0.02f),
                    p.Target.y + Mathf.Sin(ang) * (p.BoxH * 0.5f + p.H * 0.02f), p.Target.z - 0.2f);
                sp.Sr.transform.localRotation = Quaternion.Euler(0f, 0f, ((float)p.Rng.NextDouble() - 0.5f) * 70f);
                sp.Sr.sprite = Sprite.Create(p.SparkTex[p.Rng.Next(p.SparkTex.Length)], sp.Sr.sprite.rect, new Vector2(0.5f, 0.5f), sp.Sr.sprite.pixelsPerUnit);
                sp.Next = t + 0.12f + 0.25f * (float)p.Rng.NextDouble();
            }
            var left = sp.Next - t;
            sp.Sr.color = new Color(0.85f, 0.93f, 1f, left > 0.06f ? 0.9f : 0f);
        }
    }
}
