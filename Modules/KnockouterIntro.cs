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
/// ノックアウターを引いたホストの役職の発表の演出 (TOH_Zero)。MOD を入れているホストの画面だけ。試合には影響しない。
///   0.0 秒  発表の後ろが夜の試合会場になる (暗い客席・揺れる 2 本のスポットライト・下にリングのロープ・客席のカメラのフラッシュ)
///   0.35 秒 役職名の後ろに燃えるような橙の光
///   本来の説明文は役職名のすぐ下にそろえる
///   1.0 秒  左から赤いグローブが飛んできて右上を殴る。白く光って画面が揺れ、衝撃の輪が広がり、赤い「K.O.」が叩きつけられる
/// 百烈 (10 回に 1 回): 左右のグローブが交互に 8 発殴ってから最後の一発
/// 絵は全部ここで作る (画像ファイルは使わない)。発表の画面の子にするので、発表が消えると一緒に消える
/// </summary>
public static class KnockouterIntro
{
    private const float SkyIn = 0.3f, GlowAt = 0.35f, GlowIn = 0.4f, TextIn = 0.25f;
    private const float PunchAt = 1.0f, FlyTime = 0.12f, FlashFade = 0.3f, ShakeTime = 0.35f, RingTime = 0.6f, KoIn = 0.18f;
    private const float RareChance = 0.1f, RareGap = 0.07f;
    private const int RareJabs = 8, FlashCount = 14;

    /// <summary>発表 (IntroCutscene.ShowRole の前) から呼ぶ。ホストがノックアウターの時だけ演出を始める</summary>
    public static void TryPlay(IntroCutscene intro)
    {
        try
        {
            if (intro == null || PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.GetCustomRole() != CustomRoles.Knockouter) return;
            intro.StartCoroutine(Co(intro).WrapToIl2Cpp());
        }
        catch (Exception ex) { Logger.Exception(ex, nameof(KnockouterIntro)); }
    }

    private static IEnumerator Co(IntroCutscene intro)
    {
        yield return new WaitForSeconds(0.05f);
        Parts parts = null;
        try { parts = Build(intro); }
        catch (Exception ex) { Logger.Exception(ex, nameof(KnockouterIntro)); }
        if (parts == null) yield break;
        Logger.Info($"ノックアウターの発表の演出を始めた (百烈={parts.Rare})", nameof(KnockouterIntro));
        var t0 = Time.time;
        var sounded = 0;
        while (intro != null && parts.Root != null)
        {
            try { Step(parts, Time.time - t0, ref sounded); }
            catch (Exception ex) { Logger.Exception(ex, nameof(KnockouterIntro)); yield break; }
            yield return null;
        }
    }

    private sealed class Jab { public SpriteRenderer Glove, Shine; public float At; public Vector3 From, To; }

    private sealed class Parts
    {
        public GameObject Root;
        public float W, H;
        public Vector3 Center, Hit, RootPos;
        public bool Rare;
        public SpriteRenderer Arena, Floor, Glow, Flash, Ring;
        public SpriteRenderer[] Spots = new SpriteRenderer[2], Ropes = new SpriteRenderer[3], Flashes = new SpriteRenderer[FlashCount];
        public Vector2[] FlashPos = new Vector2[FlashCount];
        public float[] FlashAt = new float[FlashCount], FlashEvery = new float[FlashCount];
        public float GlowSize, RingSize;
        public readonly List<Jab> Jabs = new();
        public TextMeshPro Ko;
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

        var root = new GameObject("ZeroKnockouterIntro") { layer = layer };
        root.transform.SetParent(tf, false);
        var p = new Parts { Root = root, W = w, H = h, Center = new Vector3(c.x, c.y, z), RootPos = root.transform.localPosition };
        var rng = new System.Random();
        p.Rare = UnityEngine.Random.value < RareChance;

        // 会場: 暗い地と、下ほど赤く照らされた床
        p.Arena = Quad(root, "Arena", Solid(), c.x, c.y, z, w, h, layer);
        p.Floor = Quad(root, "Floor", Tex(4, 64, (x, y) => { var k = Mathf.Clamp01(0.5f - y); return k * k; }), c.x, c.y - h * 0.25f, z - 0.01f, w, h * 0.5f, layer);
        // スポットライト (上が細く下が広い光の筋)
        var cone = Tex(32, 128, (x, y) =>
        {
            var v = y + 0.5f; // 0 = 下, 1 = 上
            var half = 0.06f + 0.42f * (1f - v);
            var edge = Mathf.Clamp01(1f - Mathf.Abs(x) / half);
            return edge * edge * (0.35f + 0.65f * v);
        });
        for (var i = 0; i < 2; i++)
            p.Spots[i] = Quad(root, "Spot", cone, c.x + (i == 0 ? -0.28f : 0.28f) * w, c.y + h * 0.1f, z - 0.02f, w * 0.45f, h * 1.1f, layer);
        // 客席のカメラのフラッシュ (上の方でときどき光る)
        var dot = Tex(16, 16, (x, y) => { var d = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y) * 2f); return d * d; });
        for (var i = 0; i < FlashCount; i++)
        {
            p.FlashPos[i] = new Vector2(c.x + ((float)rng.NextDouble() - 0.5f) * w, c.y + h * (0.05f + 0.4f * (float)rng.NextDouble()));
            p.FlashAt[i] = (float)rng.NextDouble() * 2f;
            p.FlashEvery[i] = 0.9f + 1.6f * (float)rng.NextDouble();
            var s = 0.12f + 0.12f * (float)rng.NextDouble();
            p.Flashes[i] = Quad(root, "CameraFlash", dot, p.FlashPos[i].x, p.FlashPos[i].y, z - 0.03f, s, s, layer);
        }
        // リングのロープ (下の方に 3 本)
        for (var i = 0; i < 3; i++)
            p.Ropes[i] = Quad(root, "Rope", Tex(4, 8, (x, y) => 1f - Mathf.Abs(y) * 1.4f), c.x, c.y - h * (0.2f + 0.09f * i), z - 0.04f, w, 0.07f, layer);
        // 役職名の後ろの燃える光
        p.GlowSize = h * 0.55f;
        p.Glow = Quad(root, "Glow", dot, rp.x, rp.y, z - 0.06f, p.GlowSize * 1.6f, p.GlowSize, layer);

        if (intro.YouAreText != null) intro.YouAreText.gameObject.SetActive(false);
        p.Intro = intro;
        var src = intro.RoleBlurbText != null ? intro.RoleBlurbText : intro.RoleText;
        var half = intro.RoleText.textBounds.extents.y * rt.lossyScale.y / scale;

        // 殴る所 (右上) と、グローブ
        p.Hit = new Vector3(c.x + w * 0.3f, c.y + h * 0.22f, rz - 0.3f);
        var glove = Tex(64, 64, (x, y) => Mathf.Clamp01((0.5f - Mathf.Sqrt(x * x + y * y)) * 12f));
        var shine = Tex(32, 32, (x, y) => { var d = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y) * 2f); return d * d * d; });
        var gs = h * 0.2f;
        var jabs = p.Rare ? RareJabs + 1 : 1;
        for (var n = 0; n < jabs; n++)
        {
            var last = n == jabs - 1;
            var fromLeft = last || n % 2 == 0;
            var jab = new Jab
            {
                At = PunchAt + n * RareGap,
                From = new Vector3(fromLeft ? c.x - w * 0.6f : c.x + w * 0.6f, p.Hit.y + (fromLeft ? -0.3f : 0.3f), rz - 0.35f - n * 0.01f),
                To = p.Hit + new Vector3(last ? -gs * 0.3f : (fromLeft ? -gs * 0.6f : gs * 0.6f), last ? 0f : ((float)rng.NextDouble() - 0.5f) * gs, -0.35f - n * 0.01f),
                Glove = Quad(root, "Glove", glove, 0f, 0f, rz - 0.35f, gs * (last ? 1.2f : 0.9f), gs * (last ? 1.2f : 0.9f), layer),
                Shine = Quad(root, "GloveShine", shine, 0f, 0f, rz - 0.36f, gs * 0.45f, gs * 0.45f, layer),
            };
            p.Jabs.Add(jab);
        }
        // 衝撃の輪・白い光・K.O.
        p.RingSize = h * 0.7f;
        p.Ring = Quad(root, "Ring", Tex(64, 64, (x, y) => { var r = Mathf.Sqrt(x * x + y * y); return Mathf.Clamp01(1f - Mathf.Abs(r - 0.44f) / 0.05f); }), p.Hit.x, p.Hit.y, rz - 0.32f, 0.1f, 0.1f, layer);
        p.Flash = Quad(root, "Flash", Solid(), c.x, c.y, rz - 0.5f, w, h, layer);
        p.Ko = CloneText(intro.RoleText, root, "KO", layer);
        p.Ko.text = "K.O.";
        p.Ko.fontSize = intro.RoleText.fontSize * 1.6f;
        p.Ko.fontStyle = FontStyles.Bold | FontStyles.Italic;
        p.Ko.color = new Color(1f, 0.13f, 0.1f, 0f);
        p.Ko.outlineColor = new Color32(255, 255, 255, 255);
        p.Ko.outlineWidth = 0.2f;
        PlaceAt(p.Ko, tf, p.Hit.x, p.Hit.y - h * 0.02f, rz - 0.4f);
        return p;
    }

    private static void Step(Parts p, float t, ref int sounded)
    {
        var k = Mathf.Clamp01(t / SkyIn);
        p.Arena.color = new Color(0.035f, 0.02f, 0.03f, 1f);
        p.Floor.color = new Color(0.45f, 0.08f, 0.05f, 0.55f * k);
        // スポットライト: 左右に揺れる
        for (var i = 0; i < 2; i++)
        {
            var ph = t * (0.7f + 0.2f * i) * 6.283f * 0.35f + i * 2f;
            p.Spots[i].transform.localRotation = Quaternion.Euler(0f, 0f, (i == 0 ? -14f : 14f) + 10f * Mathf.Sin(ph));
            p.Spots[i].color = new Color(1f, 0.93f, 0.75f, 0.22f * k);
        }
        for (var i = 0; i < p.Ropes.Length; i++)
            p.Ropes[i].color = i == 1 ? new Color(0.95f, 0.95f, 0.95f, 0.8f * k) : new Color(0.85f, 0.1f, 0.1f, 0.85f * k);
        // カメラのフラッシュ: 一瞬光って消える
        for (var i = 0; i < FlashCount; i++)
        {
            var ft = (t + p.FlashAt[i]) % p.FlashEvery[i];
            var a = ft < 0.12f ? 1f - ft / 0.12f : 0f;
            p.Flashes[i].color = new Color(1f, 1f, 1f, a * 0.9f * k);
        }
        // 燃える光 (ゆらめく)
        var gk = Ease((t - GlowAt) / GlowIn);
        var flicker = 0.85f + 0.15f * Mathf.Sin(t * 9f) * Mathf.Sin(t * 5.3f + 1f);
        p.Glow.color = new Color(1f, 0.45f, 0.1f, 0.55f * gk * flicker);
        // 本来の説明文は役職名のすぐ下へ (文字が入れ替わることがあるので、始めの 1.5 秒は毎回合わせる)

        // グローブ: 飛んできて当たり、少し跳ね返って消える (最後の一発は当たったまま少し残る)
        var lastHit = -1f;
        for (var n = 0; n < p.Jabs.Count; n++)
        {
            var j = p.Jabs[n];
            var st = t - j.At;
            var final = n == p.Jabs.Count - 1;
            if (st < 0f) { j.Glove.color = j.Shine.color = Color.clear; continue; }
            var fly = Mathf.Clamp01(st / FlyTime);
            var back = Mathf.Clamp01((st - FlyTime) / 0.15f);
            var pos = Vector3.Lerp(j.From, j.To, fly * fly) + (j.From - j.To).normalized * (final ? 0.15f : 0.4f) * back;
            j.Glove.transform.localPosition = pos;
            j.Shine.transform.localPosition = pos + new Vector3(-0.08f, 0.1f, -0.01f) * j.Glove.transform.localScale.x;
            var fade = final ? 1f - Mathf.Clamp01((st - 0.9f) / 0.4f) : 1f - Mathf.Clamp01((st - FlyTime - 0.1f) / 0.12f);
            j.Glove.color = new Color(0.9f, 0.1f, 0.12f, fade);
            j.Shine.color = new Color(1f, 1f, 1f, 0.75f * fade);
            if (st >= FlyTime)
            {
                lastHit = st - FlyTime;
                if (sounded <= n)
                {
                    sounded = n + 1;
                    PlayClink(final ? 1f : 0.6f);
                    if (final && PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.KillSfx != null)
                        SoundManager.Instance.PlaySound(PlayerControl.LocalPlayer.KillSfx, false, 0.8f);
                }
            }
        }
        var finalHit = sounded >= p.Jabs.Count;
        // 白い光 (最後の一発で強く)
        p.Flash.color = lastHit < 0f ? Color.clear : new Color(1f, 1f, 1f, (finalHit ? 0.7f : 0.25f) * (1f - Mathf.Clamp01(lastHit / FlashFade)));
        if (!finalHit) return;
        var since = t - (p.Jabs[^1].At + FlyTime);
        // 画面の揺れ
        var shake = 1f - Mathf.Clamp01(since / ShakeTime);
        p.Root.transform.localPosition = p.RootPos + new Vector3(Mathf.Sin(since * 90f), Mathf.Cos(since * 70f), 0f) * 0.12f * shake;
        // 衝撃の輪
        var rk = Mathf.Clamp01(since / RingTime);
        var rs = p.RingSize * Ease(rk);
        p.Ring.transform.localScale = new Vector3(rs, rs, 1f);
        p.Ring.color = new Color(1f, 0.85f, 0.5f, 0.8f * (1f - rk));
        // K.O. : 大きい所から叩きつけられ、少し傾いたまま残る
        var kk = Mathf.Clamp01(since / KoIn);
        var ks = Mathf.Lerp(2.4f, 1f, Ease(kk)) * (1f + 0.04f * Mathf.Sin(since * 6f) * kk);
        p.Ko.transform.localScale = new Vector3(ks, ks, 1f);
        p.Ko.transform.localRotation = Quaternion.Euler(0f, 0f, 8f);
        p.Ko.alpha = kk;
    }
}
