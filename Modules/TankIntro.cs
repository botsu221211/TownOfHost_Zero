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
/// タンクを引いたホストの役職の発表の演出 (TOH_Zero)。MOD を入れているホストの画面だけ。試合には影響しない。
/// 戦車の「砲手ののぞき窓」から見た画面 (ノックアウターと違い、飛んでくる物や叩きつける文字は使わない):
///   0.0 秒  画面が暗い緑の暗視の色になり、丸いのぞき窓のふち・走査線・隅の計器 (弾薬・距離) が出る
///   0.3 秒  照準 (十字と目盛り) が揺れながら役職名へ寄っていき、0.9 秒で役職名に重なって赤くなる (「目標捕捉」が点滅)
///   本来の説明文は役職名のすぐ下にそろえる
///   1.4 秒  発射: 画面が白く光り、反動で画面ごと大きく下にはね、下の左右から砲煙が湧く
///   1.75 秒 遠くで着弾: 照準の真ん中に小さな火の玉と、立ちのぼる黒い煙
/// 連射 (10 回に 1 回): 3 発撃つ (着弾も 3 か所)
/// 絵は全部ここで作る (画像ファイルは使わない)。発表の画面の子にするので、発表が消えると一緒に消える
/// </summary>
public static class TankIntro
{
    private const float SkyIn = 0.3f, TextIn = 0.25f;
    private const float AimAt = 0.3f, AimTime = 0.6f, FireAt = 1.4f, RareGap = 0.3f, FlightTime = 0.35f;
    private const float KickTime = 0.4f, SmokeTime = 1.6f, BlastTime = 1.0f;
    private const float RareChance = 0.1f;
    private const int Ticks = 4, SmokePuffs = 8, Scanlines = 64;
    private static readonly Color HudGreen = new(0.55f, 1f, 0.55f, 1f), LockRed = new(1f, 0.25f, 0.2f, 1f);

    /// <summary>発表 (IntroCutscene.ShowRole の前) から呼ぶ。ホストがタンクの時だけ演出を始める</summary>
    public static void TryPlay(IntroCutscene intro)
    {
        try
        {
            if (intro == null || PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.GetCustomRole() != CustomRoles.Tank) return;
            intro.StartCoroutine(Co(intro).WrapToIl2Cpp());
        }
        catch (Exception ex) { Logger.Exception(ex, nameof(TankIntro)); }
    }

    private static IEnumerator Co(IntroCutscene intro)
    {
        yield return new WaitForSeconds(0.05f);
        Parts parts = null;
        try { parts = Build(intro); }
        catch (Exception ex) { Logger.Exception(ex, nameof(TankIntro)); }
        if (parts == null) yield break;
        Logger.Info($"タンクの発表の演出を始めた (連射={parts.Rare})", nameof(TankIntro));
        var t0 = Time.time;
        var sounded = 0;
        while (intro != null && parts.Root != null)
        {
            try { Step(parts, Time.time - t0, ref sounded); }
            catch (Exception ex) { Logger.Exception(ex, nameof(TankIntro)); yield break; }
            yield return null;
        }
    }

    private sealed class Shot
    {
        public float At;
        public Vector3 Target;
        public SpriteRenderer Fire, Glow;
        public SpriteRenderer[] Smoke = new SpriteRenderer[3];
    }

    private sealed class Parts
    {
        public GameObject Root, Reticle;
        public float W, H;
        public Vector3 RootPos, AimFrom, AimTo;
        public bool Rare;
        public SpriteRenderer Tint, Lines, Scope, Flash;
        public readonly List<SpriteRenderer> ReticleParts = new();
        public SpriteRenderer[] Puffs = new SpriteRenderer[SmokePuffs];
        public Vector3[] PuffFrom = new Vector3[SmokePuffs], PuffTo = new Vector3[SmokePuffs];
        public float[] PuffSize = new float[SmokePuffs];
        public readonly List<Shot> Shots = new();
        public TextMeshPro Lock, Ammo, Range, Hit;
        public IntroCutscene Intro;
        public int AmmoLeft;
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

        var root = new GameObject("ZeroTankIntro") { layer = layer };
        root.transform.SetParent(tf, false);
        var p = new Parts { Root = root, W = w, H = h, RootPos = root.transform.localPosition, Intro = intro };
        var rng = new System.Random();
        p.Rare = UnityEngine.Random.value < RareChance;
        var shots = p.Rare ? 3 : 1;
        p.AmmoLeft = 5;

        // 暗視の緑と走査線
        p.Tint = Quad(root, "Tint", Tex(4, 64, (x, y) => 0.75f + 0.25f * Mathf.Abs(y) * 2f), c.x, c.y, z, w, h, layer);
        p.Lines = Quad(root, "Scanlines", Tex(4, Scanlines * 2, (x, y) => Mathf.Repeat((y + 0.5f) * Scanlines, 1f) < 0.5f ? 1f : 0f), c.x, c.y, z - 0.01f, w, h, layer);
        // 丸いのぞき窓 (外は黒)。横長の画面でも丸く見えるように、横を縦横比で伸ばして計る
        var aspect = w / h;
        p.Scope = Quad(root, "Scope", Tex(256, 128, (x, y) =>
        {
            var r = Mathf.Sqrt(x * x * aspect * aspect + y * y);
            return Mathf.Clamp01((r - 0.42f) / 0.06f);
        }), c.x, c.y, rz - 0.25f, w, h, layer);

        if (intro.YouAreText != null) intro.YouAreText.gameObject.SetActive(false);
        var src = intro.RoleBlurbText != null ? intro.RoleBlurbText : intro.RoleText;
        var half = intro.RoleText.textBounds.extents.y * rt.lossyScale.y / scale;

        // 照準: 十字 (真ん中は空ける)・下の目盛り・小さな輪。親ごと動かす
        var ret = new GameObject("Reticle") { layer = layer };
        ret.transform.SetParent(root.transform, false);
        p.Reticle = ret;
        var u = h * 0.07f;
        var line = Solid();
        void Bar(float x, float y, float bw, float bh) => p.ReticleParts.Add(Quad(ret, "ReticleBar", line, x, y, 0f, bw, bh, layer));
        Bar(-u * 2.2f, 0f, u * 2.4f, u * 0.05f);
        Bar(u * 2.2f, 0f, u * 2.4f, u * 0.05f);
        Bar(0f, u * 1.9f, u * 0.05f, u * 2.2f);
        Bar(0f, -u * 2.2f, u * 0.05f, u * 2.8f);
        for (var i = 0; i < Ticks; i++) Bar(0f, -u * (1.2f + 0.6f * i), u * (0.5f - 0.08f * i), u * 0.04f);
        p.ReticleParts.Add(Quad(ret, "ReticleRing", Tex(64, 64, (x, y) => { var r = Mathf.Sqrt(x * x + y * y); return Mathf.Clamp01(1f - Mathf.Abs(r - 0.45f) / 0.04f); }), 0f, 0f, 0f, u * 1.4f, u * 1.4f, layer));
        p.AimTo = new Vector3(rp.x, rp.y, rz - 0.3f);
        p.AimFrom = p.AimTo + new Vector3(w * 0.22f, -h * 0.18f, 0f);
        ret.transform.localPosition = p.AimFrom;

        // 計器の文字 (隅) と「目標捕捉」「命中」
        TextMeshPro Hud(string name, float x, float y, float size)
        {
            var t = CloneText(src, root, name, layer);
            t.fontSize = src.fontSize * size;
            t.color = new Color(HudGreen.r, HudGreen.g, HudGreen.b, 0f);
            PlaceAt(t, tf, x, y, rz - 0.3f);
            return t;
        }
        p.Ammo = Hud("Ammo", c.x - w * 0.28f, c.y - h * 0.36f, 0.7f);
        p.Range = Hud("Range", c.x + w * 0.28f, c.y - h * 0.36f, 0.7f);
        p.Lock = Hud("Lock", rp.x + u * 3.4f, rp.y - u * 1.6f, 0.65f);
        p.Lock.text = "目標捕捉";
        p.Hit = CloneText(intro.RoleText, root, "Hit", layer);
        p.Hit.text = "命中";
        p.Hit.fontSize = intro.RoleText.fontSize * 0.9f;
        p.Hit.fontStyle = FontStyles.Bold;
        p.Hit.color = new Color(1f, 0.2f, 0.15f, 0f);
        p.Hit.outlineColor = new Color32(255, 255, 255, 255);
        p.Hit.outlineWidth = 0.15f;
        PlaceAt(p.Hit, tf, rp.x - u * 3.6f, rp.y + u * 1.8f, rz - 0.35f);

        // 着弾 (遠く): 照準の真ん中あたり。連射の時は少しずつずらす
        var dot = Tex(32, 32, (x, y) => { var d = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y) * 2f); return d * d; });
        for (var n = 0; n < shots; n++)
        {
            var shot = new Shot
            {
                At = FireAt + n * RareGap,
                Target = p.AimTo + new Vector3((n - (shots - 1) / 2f) * u * 1.6f, -u * 0.3f, 0.05f),
            };
            shot.Glow = Quad(root, "BlastGlow", dot, shot.Target.x, shot.Target.y, rz - 0.27f, u * 3f, u * 2f, layer);
            shot.Fire = Quad(root, "BlastFire", dot, shot.Target.x, shot.Target.y, rz - 0.28f, 0.1f, 0.1f, layer);
            for (var i = 0; i < shot.Smoke.Length; i++)
                shot.Smoke[i] = Quad(root, "BlastSmoke", dot, shot.Target.x, shot.Target.y, rz - 0.265f, u, u, layer);
            p.Shots.Add(shot);
        }
        // 砲煙 (下の左右から湧く)
        for (var i = 0; i < SmokePuffs; i++)
        {
            var left = i % 2 == 0;
            var sx = left ? -1f : 1f;
            p.PuffFrom[i] = new Vector3(c.x + sx * w * (0.3f + 0.15f * (float)rng.NextDouble()), c.y - h * 0.55f, rz - 0.26f);
            p.PuffTo[i] = new Vector3(c.x + sx * w * (0.12f + 0.25f * (float)rng.NextDouble()), c.y - h * (0.15f + 0.25f * (float)rng.NextDouble()), rz - 0.26f);
            p.PuffSize[i] = h * (0.25f + 0.2f * (float)rng.NextDouble());
            p.Puffs[i] = Quad(root, "MuzzleSmoke", dot, p.PuffFrom[i].x, p.PuffFrom[i].y, rz - 0.26f, p.PuffSize[i], p.PuffSize[i], layer);
        }
        p.Flash = Quad(root, "Flash", Solid(), c.x, c.y, rz - 0.5f, w, h, layer);
        return p;
    }

    private static void Step(Parts p, float t, ref int sounded)
    {
        var k = Mathf.Clamp01(t / SkyIn);
        // 暗視の緑・走査線 (ゆっくり流れる)・のぞき窓
        p.Tint.color = new Color(0.03f, 0.13f, 0.05f, 0.92f * k);
        p.Lines.color = new Color(0f, 0f, 0f, 0.22f * k);
        p.Lines.transform.localPosition = new Vector3(p.Lines.transform.localPosition.x, p.Tint.transform.localPosition.y + Mathf.Repeat(t * 0.08f, p.H / Scanlines * 2f), p.Lines.transform.localPosition.z);
        p.Scope.color = new Color(0f, 0f, 0f, k);

        // 照準: 揺れながら役職名へ寄って止まる。重なったら赤くなる
        var ak = Ease((t - AimAt) / AimTime);
        var wobble = (1f - ak) * p.H * 0.02f;
        var aim = Vector3.Lerp(p.AimFrom, p.AimTo, ak) + new Vector3(Mathf.Sin(t * 11f) * wobble, Mathf.Cos(t * 8f) * wobble, 0f);
        var locked = ak >= 1f;
        var lockBlink = locked && Mathf.Repeat(t * 4f, 1f) < 0.6f;
        var rc = locked ? LockRed : HudGreen;
        foreach (var part in p.ReticleParts) part.color = new Color(rc.r, rc.g, rc.b, 0.9f * k);
        // 計器: 弾薬は撃つたびに減る。距離は照準が寄る間に数字が回る
        var fired = 0;
        foreach (var s in p.Shots) if (t >= s.At) fired++;
        p.Ammo.text = "弾薬 " + new string('■', p.AmmoLeft - fired) + new string('□', fired);
        p.Ammo.alpha = k;
        p.Range.text = $"距離 {Mathf.RoundToInt(Mathf.Lerp(3200f, 1250f, ak)):N0}m";
        p.Range.alpha = k;
        p.Lock.alpha = lockBlink && fired == 0 ? 1f : 0f;
        p.Lock.color = new Color(LockRed.r, LockRed.g, LockRed.b, p.Lock.alpha);

        // 発射: 反動で画面ごと下へはねる・白い光・砲煙
        var kick = 0f;
        var flash = 0f;
        for (var n = 0; n < p.Shots.Count; n++)
        {
            var since = t - p.Shots[n].At;
            if (since < 0f) continue;
            if (sounded <= n * 2)
            {
                sounded = n * 2 + 1;
                PlayClink(0.9f); // 発射の音
            }
            if (since < KickTime) kick = Mathf.Max(kick, Mathf.Sin(Mathf.Clamp01(since / KickTime) * Mathf.PI) * (1f - since / KickTime));
            flash = Mathf.Max(flash, 1f - Mathf.Clamp01(since / 0.15f));
        }
        p.Root.transform.localPosition = p.RootPos + new Vector3(Mathf.Sin(t * 70f) * 0.03f * kick, -p.H * 0.06f * kick, 0f);
        p.Reticle.transform.localPosition = aim + new Vector3(0f, p.H * 0.03f * kick, 0f);
        p.Flash.color = new Color(1f, 1f, 0.85f, 0.85f * flash);
        var firstFire = t - p.Shots[0].At;
        for (var i = 0; i < SmokePuffs; i++)
        {
            var sk = Mathf.Clamp01((firstFire - i * 0.03f) / SmokeTime);
            if (firstFire < 0f || sk <= 0f) { p.Puffs[i].color = Color.clear; continue; }
            var e = Ease(sk * 1.6f);
            p.Puffs[i].transform.localPosition = Vector3.Lerp(p.PuffFrom[i], p.PuffTo[i], e);
            var size = p.PuffSize[i] * (0.6f + 0.8f * e);
            p.Puffs[i].transform.localScale = new Vector3(size, size, 1f);
            p.Puffs[i].color = new Color(0.55f, 0.6f, 0.55f, 0.75f * (1f - sk));
        }

        // 遠くで着弾: 小さな火の玉が膨らんで消え、黒い煙が立ちのぼる
        var hitShown = false;
        for (var n = 0; n < p.Shots.Count; n++)
        {
            var s = p.Shots[n];
            var since = t - s.At - FlightTime;
            if (since < 0f)
            {
                s.Fire.color = s.Glow.color = Color.clear;
                foreach (var sm in s.Smoke) sm.color = Color.clear;
                continue;
            }
            hitShown = true;
            if (sounded <= n * 2 + 1)
            {
                sounded = n * 2 + 2;
                if (PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.KillSfx != null)
                    SoundManager.Instance.PlaySound(PlayerControl.LocalPlayer.KillSfx, false, 0.6f);
            }
            var bk = Mathf.Clamp01(since / BlastTime);
            var fs = p.H * 0.09f * Ease(Mathf.Clamp01(since / 0.15f)) * (1f - 0.3f * bk);
            s.Fire.transform.localScale = new Vector3(fs * 1.3f, fs, 1f);
            s.Fire.color = new Color(1f, Mathf.Lerp(0.9f, 0.4f, bk), 0.2f, 1f - bk);
            s.Glow.color = new Color(1f, 0.6f, 0.2f, 0.5f * (1f - bk));
            for (var i = 0; i < s.Smoke.Length; i++)
            {
                var sk = Mathf.Clamp01((since - 0.1f - i * 0.12f) / 1.4f);
                var rise = p.H * (0.03f + 0.12f * sk) * (1f + 0.3f * i);
                s.Smoke[i].transform.localPosition = s.Target + new Vector3(Mathf.Sin(t * 2f + i) * 0.05f, rise, -0.01f * i);
                var ss = p.H * (0.05f + 0.07f * sk);
                s.Smoke[i].transform.localScale = new Vector3(ss, ss, 1f);
                s.Smoke[i].color = new Color(0.05f, 0.08f, 0.05f, sk > 0f ? 0.75f * (1f - sk) : 0f);
            }
        }

        p.Hit.alpha = 0f; // 「命中」の判は出さない
    }
}
