using System;
using System.Collections;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using TMPro;
using UnityEngine;
using Mathf = TownOfHostZero.Modules.FastMath; // Unity の Mathf は遅いので (FastMath)
using V2 = System.Numerics.Vector2;

using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Modules.IntroParts;

namespace TownOfHostZero.Modules;

/// <summary>
/// 執行官を引いたホストの役職の発表の演出 (TOH_Zero)。MOD を入れているホストの画面だけ。試合には影響しない。
/// 照準器の画面 (HUD) で、役職名を狙って撃つ。絵は細い線・輪・文字だけで描き、すっきりさせる:
///   0.0 秒  暗い夜の地。上の両角に赤と青のサイレンの光。上下から黒い帯 (映画の画面) が入る
///   0.25 秒 画面いっぱいの細い十字線と、目盛りのついた輪が回りながら出る。役職名の四隅の外から、角かっこが寄ってくる
///           左上に「TARGET」、右下に距離の数字 (減っていく)
///   1.25 秒 角かっこが役職名をぴたりと囲み、赤くなって「LOCKED」
///   1.5 秒  発射。右から光の筋が役職名へ走り、白く光って画面が揺れ、輪がはじけて広がる。役職名の後ろに金の光
/// 三点射 (10 回に 1 回): 0.12 秒おきに 3 発
/// 絵は全部ここで作る (画像ファイルは使わない)。発表の画面の子にするので、発表が消えると一緒に消える
/// </summary>
public static class EnforcerIntro
{
    private const float SkyIn = 0.3f, HudAt = 0.25f, HudIn = 0.35f, TextIn = 0.25f;
    private const float LockAt = 1.25f, ShotAt = 1.5f, BurstGap = 0.12f, TracerTime = 0.07f;
    private const float FlashFade = 0.25f, ShakeTime = 0.3f, PopTime = 0.45f;
    private const float BurstChance = 0.1f;
    private static readonly Color Hud = new(0.85f, 0.95f, 1f), Red = new(1f, 0.22f, 0.2f), GoldGlow = new(1f, 0.75f, 0.25f);

    /// <summary>発表 (IntroCutscene.ShowRole の前) から呼ぶ。ホストが執行官の時だけ演出を始める</summary>
    public static void TryPlay(IntroCutscene intro)
    {
        try
        {
            if (intro == null || PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.GetCustomRole() != CustomRoles.Enforcer) return;
            intro.StartCoroutine(Co(intro).WrapToIl2Cpp());
        }
        catch (Exception ex) { Logger.Exception(ex, nameof(EnforcerIntro)); }
    }

    private static IEnumerator Co(IntroCutscene intro)
    {
        yield return new WaitForSeconds(0.05f);
        Parts parts = null;
        try { parts = Build(intro); }
        catch (Exception ex) { Logger.Exception(ex, nameof(EnforcerIntro)); }
        if (parts == null) yield break;
        Logger.Info($"執行官の発表の演出を始めた (三点射={parts.Shots > 1})", nameof(EnforcerIntro));
        var t0 = Time.time;
        var fired = 0;
        var locked = false;
        while (intro != null && parts.Root != null)
        {
            try { Step(parts, Time.time - t0, ref fired, ref locked); }
            catch (Exception ex) { Logger.Exception(ex, nameof(EnforcerIntro)); yield break; }
            yield return null;
        }
    }

    private sealed class Parts
    {
        public GameObject Root;
        public float W, H;
        public Vector3 RootPos, Target;
        public float BoxW, BoxH, RingSize;
        public int Shots;
        public SpriteRenderer Night, SirenRed, SirenBlue, BarTop, BarBottom, LineH, LineV, Ring, RingInner, Pop, Tracer, Glow, Flash;
        public SpriteRenderer[] Corners = new SpriteRenderer[4];
        public TextMeshPro Tag, Dist;
        public IntroCutscene Intro;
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

        var root = new GameObject("ZeroEnforcerIntro") { layer = layer };
        root.transform.SetParent(tf, false);
        var p = new Parts { Root = root, W = w, H = h, RootPos = root.transform.localPosition, Target = new Vector3(rp.x, rp.y, rz - 0.3f) };
        p.Shots = UnityEngine.Random.value < BurstChance ? 3 : 1;

        // 夜の地・サイレンの光
        p.Night = Quad(root, "Night", Solid(), c.x, c.y, z, w, h, layer);
        var dot = Tex(32, 32, (x, y) => { var d = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y) * 2f); return d * d; });
        var siren = h * 1.1f;
        p.SirenRed = Quad(root, "SirenRed", dot, c.x - w * 0.5f, c.y + h * 0.5f, z - 0.01f, siren, siren, layer);
        p.SirenBlue = Quad(root, "SirenBlue", dot, c.x + w * 0.5f, c.y + h * 0.5f, z - 0.01f, siren, siren, layer);
        // 映画の画面の黒い帯
        p.BarTop = Quad(root, "BarTop", Solid(), c.x, c.y + h * 0.5f, z - 0.02f, w, h * 0.11f, layer);
        p.BarBottom = Quad(root, "BarBottom", Solid(), c.x, c.y - h * 0.5f, z - 0.02f, w, h * 0.11f, layer);

        // 照準器: 画面いっぱいの細い十字線・目盛りの輪・内側の細い輪
        var line = Tex(4, 4, (_, _) => 1f);
        p.LineH = Quad(root, "LineH", line, rp.x, rp.y, z - 0.03f, w, 0.012f, layer);
        p.LineV = Quad(root, "LineV", line, rp.x, rp.y, z - 0.03f, 0.012f, h, layer);
        intro.RoleText.ForceMeshUpdate();
        var halfH = intro.RoleText.textBounds.extents.y * rt.lossyScale.y / scale;
        var halfW = intro.RoleText.textBounds.extents.x * rt.lossyScale.x / scale;
        p.BoxW = halfW * 2f + h * 0.06f;
        p.BoxH = halfH * 2f + h * 0.05f;
        p.RingSize = Mathf.Max(p.BoxW, p.BoxH) * 1.35f;
        p.Ring = Quad(root, "Ring", RingTexture(true), rp.x, rp.y, z - 0.04f, p.RingSize, p.RingSize, layer);
        p.RingInner = Quad(root, "RingInner", RingTexture(false), rp.x, rp.y, z - 0.04f, p.RingSize * 0.82f, p.RingSize * 0.82f, layer);
        p.Pop = Quad(root, "Pop", RingTexture(false), rp.x, rp.y, rz - 0.35f, p.RingSize, p.RingSize, layer);
        // 角かっこ (左上・右上・右下・左下の順。同じ絵を回して使う)
        var corner = CornerTexture();
        var cs = h * 0.07f;
        for (var i = 0; i < 4; i++)
        {
            p.Corners[i] = Quad(root, "Corner", corner, rp.x, rp.y, rz - 0.32f, cs, cs, layer);
            p.Corners[i].transform.localRotation = Quaternion.Euler(0f, 0f, -90f * i);
        }
        // 光の筋 (右から役職名へ)。右の端が明るい
        p.Tracer = Quad(root, "Tracer", Tex(128, 8, (x, y) => (x + 0.5f) * Mathf.Clamp01(1f - Mathf.Abs(y) * 2.2f)), rp.x, rp.y, rz - 0.33f, w * 0.6f, h * 0.012f, layer);
        p.Glow = Quad(root, "Glow", dot, rp.x, rp.y, z - 0.05f, p.BoxW * 1.8f, p.BoxH * 2.6f, layer);
        p.Flash = Quad(root, "Flash", Solid(), c.x, c.y, rz - 0.5f, w, h, layer);

        if (intro.YouAreText != null) intro.YouAreText.gameObject.SetActive(false);
        p.Intro = intro;
        var src = intro.RoleBlurbText != null ? intro.RoleBlurbText : intro.RoleText;
        // 照準器の文字 (小さく、字間を広く)
        p.Tag = HudText(src, root, "TARGET", tf, rp.x - p.BoxW * 0.5f, rp.y + p.BoxH * 0.5f + h * 0.035f, rz - 0.32f, TextAlignmentOptions.Left);
        p.Dist = HudText(src, root, "", tf, rp.x + p.BoxW * 0.5f, rp.y - p.BoxH * 0.5f - h * 0.035f, rz - 0.32f, TextAlignmentOptions.Right);
        return p;
    }

    private static TextMeshPro HudText(TextMeshPro src, GameObject root, string text, Transform tf, float x, float y, float z, TextAlignmentOptions align)
    {
        var tmp = CloneText(src, root, "HudText", root.layer);
        tmp.text = text;
        tmp.fontSize = src.fontSize * 0.45f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.characterSpacing = 18f;
        tmp.alignment = align;
        tmp.color = new Color(Hud.r, Hud.g, Hud.b, 0f);
        tmp.rectTransform.pivot = new Vector2(align == TextAlignmentOptions.Left ? 0f : 1f, 0.5f);
        tmp.transform.localPosition = new Vector3(x, y, z);
        return tmp;
    }

    /// <summary>細い輪。ticks なら外側に 24 本の目盛りと、上下左右に長い目盛り</summary>
    private static Texture2D RingTexture(bool ticks) => Tex(256, 256, (x, y) =>
    {
        var r = Mathf.Sqrt(x * x + y * y);
        var a = Mathf.Clamp01(1f - Mathf.Abs(r - 0.44f) / 0.006f);
        if (!ticks) return a;
        var ang = Mathf.Atan2(y, x) * Mathf.Rad2Deg;
        var step = Mathf.Abs(Mathf.DeltaAngle(ang, Mathf.Round(ang / 15f) * 15f));
        var major = Mathf.Abs(Mathf.DeltaAngle(ang, Mathf.Round(ang / 90f) * 90f)) < 0.8f;
        var tick = step < 0.5f && r > 0.455f && r < (major ? 0.5f : 0.475f) ? 1f : 0f;
        return Mathf.Max(a, tick);
    });

    /// <summary>角かっこ (左上の角: 上と左に伸びる細い L)。真ん中が角になるよう、右下 4 分の 1 は空ける</summary>
    private static Texture2D CornerTexture() => Tex(64, 64, (x, y) =>
    {
        const float t = 0.06f;
        var top = y > 0.5f - t * 2f && x > -0.5f + 0f && x < 0.1f ? 1f : 0f;
        var left = x < -0.5f + t * 2f && y < 0.5f && y > -0.1f ? 1f : 0f;
        return Mathf.Max(top, left);
    });

    private static void Step(Parts p, float t, ref int fired, ref bool locked)
    {
        var k = Mathf.Clamp01(t / SkyIn);
        p.Night.color = new Color(0.02f, 0.03f, 0.06f, 1f);
        var siren = Mathf.Sin(t * 8f);
        p.SirenRed.color = new Color(1f, 0.12f, 0.15f, (0.12f + 0.3f * Mathf.Max(0f, siren)) * k);
        p.SirenBlue.color = new Color(0.2f, 0.4f, 1f, (0.12f + 0.3f * Mathf.Max(0f, -siren)) * k);
        // 黒い帯: 上下から入る
        var bar = Ease(t / 0.35f);
        p.BarTop.color = p.BarBottom.color = Color.black;
        var barY = p.H * (0.5f - 0.055f * bar);
        var center = p.Night.transform.localPosition;
        p.BarTop.transform.localPosition = new Vector3(center.x, center.y + barY + p.H * 0.055f, p.BarTop.transform.localPosition.z);
        p.BarBottom.transform.localPosition = new Vector3(center.x, center.y - barY - p.H * 0.055f, p.BarBottom.transform.localPosition.z);

        // 照準器: 線と輪が出て、輪はゆっくり回る。角かっこは外から寄ってきて、ロックで赤くなる
        var hk = Ease((t - HudAt) / HudIn);
        var lockK = Ease((t - HudAt) / (LockAt - HudAt));
        if (!locked && t >= LockAt)
        {
            locked = true;
            PlayClink(0.6f);
        }
        var hudColor = locked ? Red : Hud;
        var blink = locked && t < ShotAt ? (Mathf.Repeat(t * 8f, 1f) < 0.5f ? 1f : 0.35f) : 1f;
        p.LineH.color = p.LineV.color = new Color(hudColor.r, hudColor.g, hudColor.b, 0.22f * hk);
        p.Ring.transform.localRotation = Quaternion.Euler(0f, 0f, -t * 25f);
        var ringS = p.RingSize * Mathf.Lerp(1.25f, 1f, lockK);
        p.Ring.transform.localScale = new Vector3(ringS, ringS, 1f);
        p.Ring.color = new Color(hudColor.r, hudColor.g, hudColor.b, 0.7f * hk);
        p.RingInner.transform.localRotation = Quaternion.Euler(0f, 0f, t * 40f);
        p.RingInner.color = new Color(hudColor.r, hudColor.g, hudColor.b, 0.35f * hk);
        // 撃った後に角かっこが一瞬はねる
        var since = t - ShotAt;
        var kick = since >= 0f ? Mathf.Sin(Mathf.Clamp01(since / 0.2f) * Mathf.PI) * 0.12f : 0f;
        var spread = Mathf.Lerp(1.9f, 1f, lockK) + kick;
        for (var i = 0; i < 4; i++)
        {
            var sx = i is 0 or 3 ? -1f : 1f;
            var sy = i is 0 or 1 ? 1f : -1f;
            var cs = p.Corners[i].transform.localScale.x;
            p.Corners[i].transform.localPosition = new Vector3(
                p.Target.x + sx * (p.BoxW * 0.5f * spread - cs * 0.3f),
                p.Target.y + sy * (p.BoxH * 0.5f * spread - cs * 0.3f), p.Target.z - 0.02f);
            p.Corners[i].color = new Color(hudColor.r, hudColor.g, hudColor.b, hk * blink);
        }
        p.Tag.text = locked ? "LOCKED" : "TARGET";
        p.Tag.color = new Color(hudColor.r, hudColor.g, hudColor.b, hk * blink);
        var dist = Mathf.Max(0f, 48f * (1f - lockK)) + 0.4f * Mathf.Sin(t * 30f) * (1f - lockK);
        p.Dist.text = $"DIST {Mathf.Max(0f, dist):00.0}m";
        p.Dist.color = new Color(hudColor.r, hudColor.g, hudColor.b, 0.8f * hk);

        // 発射: 光の筋が右から走り、白く光って揺れ、輪がはじける
        var lastFire = -1f;
        for (var n = 0; n < p.Shots; n++)
        {
            var st = t - (ShotAt + n * BurstGap);
            if (st < 0f) continue;
            lastFire = st;
            if (fired <= n)
            {
                fired = n + 1;
                if (PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.KillSfx != null)
                    SoundManager.Instance.PlaySound(PlayerControl.LocalPlayer.KillSfx, false, n == p.Shots - 1 ? 0.9f : 0.6f);
            }
        }
        if (lastFire >= 0f)
        {
            // 光の筋: 画面の右の外から役職名へ一瞬で伸び、すぐ細く消える
            var trk = Mathf.Clamp01(lastFire / TracerTime);
            var len = p.W * 0.6f;
            var head = Mathf.Lerp(p.Target.x + p.W * 0.6f, p.Target.x, trk);
            p.Tracer.transform.localPosition = new Vector3(head + len * 0.5f, p.Target.y, p.Target.z - 0.03f);
            var fade = 1f - Mathf.Clamp01((lastFire - TracerTime) / 0.2f);
            p.Tracer.transform.localScale = new Vector3(len, p.H * 0.012f * Mathf.Lerp(1f, 0.3f, 1f - fade), 1f);
            p.Tracer.color = new Color(1f, 0.93f, 0.7f, fade);
            // 輪がはじける
            var pk = Mathf.Clamp01(lastFire / PopTime);
            var ps = p.RingSize * Mathf.Lerp(0.6f, 2.2f, Ease(pk));
            p.Pop.transform.localScale = new Vector3(ps, ps, 1f);
            p.Pop.color = new Color(1f, 0.9f, 0.7f, 0.9f * (1f - pk));
        }
        else p.Tracer.color = p.Pop.color = Color.clear;
        // 金の光: 撃った後に役職名の後ろに残る
        var gk = since < 0f ? 0f : Ease(since / 0.3f);
        p.Glow.color = new Color(GoldGlow.r, GoldGlow.g, GoldGlow.b, 0.4f * gk * (0.9f + 0.1f * Mathf.Sin(t * 4f)));
        p.Flash.color = new Color(1f, 0.97f, 0.9f, lastFire < 0f ? 0f : 0.55f * (1f - Mathf.Clamp01(lastFire / FlashFade)));
        var shake = lastFire < 0f ? 0f : 1f - Mathf.Clamp01(lastFire / ShakeTime);
        p.Root.transform.localPosition = p.RootPos + new Vector3(Mathf.Sin(t * 90f), Mathf.Cos(t * 70f), 0f) * 0.08f * shake;
    }
}
