using System;
using System.Collections.Generic;
using UnityEngine;
using Mathf = TownOfHostZero.Modules.FastMath; // Unity の Mathf は遅いので (FastMath)

using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Modules.IntroKit;
using static TownOfHostZero.Modules.IntroStage;

namespace TownOfHostZero.Modules;

/// <summary>
/// ボマーを引いた人の役職の発表の演出 (TOH_Zero)。「爆発は芸術だ！！」:
///   0.0 秒  暗がりに黒い爆弾がひとつ (役職名は隠す)。導火線の先に火花がついて、火の粉を散らしながら爆弾へ走っていく
///           爆弾は赤くにじんで、だんだん速く脈打つ (カチ・カチ・カチ)
///   1.15 秒 爆発: 白い光・揺れ。役職名が勢いよく出る
///           色の違う衝撃の輪が 3 重に広がり、絵の具をはじいたような光の筋が放射状に飛ぶ。
///           火の粉は重さで落ちながらまたたき、煙がゆっくりふくらんで消える
/// まれに (10 回に 1 回): 虹色の爆発 (芸術)
/// </summary>
public static class BomberIntro
{
    private const float BoomAt = 1.15f;
    private static readonly float[] TickAt = { 0.45f, 0.75f, 0.95f };
    private const int FuseDots = 16, StreakCount = 36, EmberCount = 40, SmokeCount = 9, SparkCount = 18;

    public static void TryPlay(IntroCutscene intro) =>
        Play(intro, r => r == CustomRoles.Bomber, nameof(BomberIntro), Build);

    private sealed class Bit { public SpriteRenderer Sr; public float A, Speed, Size, Phase, Delay, Len; public Color Col; }

    private static Action<float> Build(IntroStage s)
    {
        var rainbow = s.R() < 0.1f;
        var x0 = s.Role.x;
        var y0 = s.Role.y;
        var z = s.BgZ;
        var R = s.H * 0.075f; // 爆弾の半径
        var bgColor = new Color(0.05f, 0.03f, 0.03f);
        var fire = new Color(1f, 0.55f, 0.15f);
        var hot = new Color(1f, 0.92f, 0.6f);
        Color[] palette = rainbow
            ? new[] { new Color(1f, 0.25f, 0.3f), new Color(1f, 0.6f, 0.1f), new Color(1f, 0.95f, 0.25f), new Color(0.3f, 1f, 0.5f), new Color(0.25f, 0.7f, 1f), new Color(0.75f, 0.35f, 1f) }
            : new[] { new Color(1f, 0.35f, 0.12f), new Color(1f, 0.62f, 0.15f), new Color(1f, 0.88f, 0.35f), new Color(1f, 0.3f, 0.55f) };
        Color Pick(int i) => palette[i % palette.Length];

        var bg = s.Backdrop(bgColor);
        var soft = Soft();
        var disc = Disc();
        // 光の筋: 片方が太くて先がとがる線
        var streakTex = Tex(128, 16, (x, y) =>
        {
            var k = x + 0.5f; // 0 = 根元, 1 = 先
            var w = 0.5f * (1f - k * 0.85f);
            return Mathf.Clamp01((w - Mathf.Abs(y)) * 14f) * Mathf.Clamp01(k * 6f);
        });

        // ───── 爆弾 ─────
        var glow = s.Quad("Glow", soft, x0, y0, z - 0.01f, R * 5f, R * 5f);
        var bombEdge = s.Quad("BombEdge", disc, x0, y0, z - 0.02f, R * 2.12f, R * 2.12f);
        var bomb = s.Quad("Bomb", disc, x0, y0, z - 0.021f, R * 2f, R * 2f);
        var shine = s.Quad("Shine", soft, x0 - R * 0.35f, y0 + R * 0.38f, z - 0.022f, R * 0.7f, R * 0.7f);
        var cap = s.Quad("Cap", Solid(), x0 + R * 0.45f, y0 + R * 0.88f, z - 0.019f, R * 0.5f, R * 0.32f);
        cap.transform.localRotation = Quaternion.Euler(0f, 0f, -30f);
        // 導火線 (口金から右上へ曲がる)。火花が通った所は消える
        var fuseFrom = new Vector2(x0 + R * 0.55f, y0 + R * 1.02f);
        Vector2 FusePoint(float k)
        {
            var p1 = fuseFrom + new Vector2(R * 0.9f, R * 1.4f);
            var p2 = fuseFrom + new Vector2(R * 2.2f, R * 0.6f);
            var p3 = fuseFrom + new Vector2(R * 2.9f, R * 1.5f);
            var u = 1f - k;
            return u * u * u * fuseFrom + 3f * u * u * k * p1 + 3f * u * k * k * p2 + k * k * k * p3;
        }
        var fuse = new List<SpriteRenderer>();
        for (var i = 0; i < FuseDots; i++)
        {
            var p = FusePoint(i / (FuseDots - 1f));
            fuse.Add(s.Quad("Fuse", disc, p.x, p.y, z - 0.018f, R * 0.17f, R * 0.17f));
        }
        var spark = s.Quad("Spark", soft, x0, y0, z - 0.03f, R, R);
        var sparkCore = s.Quad("SparkCore", disc, x0, y0, z - 0.031f, R * 0.2f, R * 0.2f);
        var sparks = new List<Bit>();
        for (var i = 0; i < SparkCount; i++)
            sparks.Add(new Bit { Sr = s.Quad("Spk", disc, x0, y0, z - 0.032f, 0.01f, 0.01f), Phase = s.R(), A = s.R() * Mathf.PI * 2f, Speed = 0.6f + 0.8f * s.R() });

        // ───── 爆発 ─────
        var flash = s.Quad("Flash", Solid(), s.C.x, s.C.y, s.RoleZ - 0.2f, s.W, s.H);
        flash.color = Color.clear;
        var core = s.Quad("Core", soft, x0, y0, z - 0.05f, 0.1f, 0.1f);
        var rings = new List<SpriteRenderer>();
        for (var i = 0; i < 3; i++) rings.Add(s.Quad("Ring", Ring(0.01f + 0.006f * i), x0, y0, z - 0.06f - i * 0.001f, 0.1f, 0.1f));
        var streaks = new List<Bit>();
        for (var i = 0; i < StreakCount; i++)
            streaks.Add(new Bit
            {
                Sr = s.Quad("Streak", streakTex, x0, y0, z - 0.07f, 0.1f, 0.01f),
                A = (i + s.R() * 0.6f) / StreakCount * Mathf.PI * 2f, Speed = s.H * (0.45f + 0.5f * s.R()),
                Len = s.H * (0.12f + 0.16f * s.R()), Size = s.H * (0.012f + 0.012f * s.R()), Delay = s.R() * 0.06f, Col = Pick(i),
            });
        var embers = new List<Bit>();
        for (var i = 0; i < EmberCount; i++)
            embers.Add(new Bit
            {
                Sr = s.Quad("Ember", disc, x0, y0, s.RoleZ - 0.05f, 0.01f, 0.01f),
                A = s.R() * Mathf.PI * 2f, Speed = s.H * (0.3f + 0.6f * s.R()), Size = 0.006f + 0.01f * s.R(),
                Phase = s.R() * 10f, Col = Pick(i + 1),
            });
        var smoke = new List<Bit>();
        for (var i = 0; i < SmokeCount; i++)
            smoke.Add(new Bit
            {
                Sr = s.Quad("Smoke", soft, x0, y0, z - 0.04f, 0.1f, 0.1f),
                A = i * Mathf.PI * 2f / SmokeCount + s.R() * 0.5f, Speed = s.H * (0.1f + 0.08f * s.R()), Size = s.H * (0.2f + 0.12f * s.R()),
            });

        // 役職名は爆発まで隠し、爆発で勢いよく出す
        var roleText = s.Intro.RoleText;
        var roleRenderer = roleText.GetComponent<MeshRenderer>();
        var rt = roleText.transform;
        var roleScale = rt.localScale;
        if (roleRenderer != null) roleRenderer.enabled = false;
        var ticks = 0;
        var boomed = false;

        return t =>
        {
            bg.color = bgColor;
            if (!boomed)
            {
                while (ticks < TickAt.Length && t >= TickAt[ticks]) { ticks++; Clink(0.15f + 0.05f * ticks); }
                var k = Mathf.Clamp01(t / BoomAt); // 火花が導火線のどこまで来たか (1 = 爆弾)
                var sp = FusePoint(1f - k);
                for (var i = 0; i < fuse.Count; i++)
                {
                    var at = i / (FuseDots - 1f);
                    Tint(fuse[i], new Color(0.55f, 0.45f, 0.35f), at <= 1f - k ? 1f : 0f);
                }
                var flick = 0.8f + 0.2f * Mathf.Sin(t * 47f) + 0.1f * Mathf.Sin(t * 91f);
                Move(spark, sp.x, sp.y); Size(spark, R * 1.3f * flick, R * 1.3f * flick); Tint(spark, fire, 0.9f);
                Move(sparkCore, sp.x, sp.y); Size(sparkCore, R * 0.3f * flick, R * 0.3f * flick); Tint(sparkCore, hot, 1f);
                // 火の粉: 火花から飛び出して、重さで落ちる
                foreach (var b in sparks)
                {
                    var life = (t * b.Speed * 2.2f + b.Phase) % 1f;
                    var a = b.A + Mathf.Floor(t * b.Speed * 2.2f + b.Phase) * 2.4f;
                    var d = life * R * 1.6f;
                    Move(b.Sr, sp.x + Mathf.Cos(a) * d, sp.y + Mathf.Sin(a) * d * 0.7f + R * 0.6f * life - R * 2.2f * life * life);
                    var sz = R * 0.12f * (1f - life);
                    Size(b.Sr, sz, sz);
                    Tint(b.Sr, life < 0.3f ? hot : fire, 1f - life);
                }
                // 爆弾: だんだん速く脈打って赤くにじむ
                var pulse = 0.5f + 0.5f * Mathf.Sin(t * (6f + 22f * k * k));
                var swell = 1f + 0.06f * k * pulse;
                Size(bomb, R * 2f * swell, R * 2f * swell);
                Size(bombEdge, R * 2.12f * swell, R * 2.12f * swell);
                Tint(bomb, Color.Lerp(new Color(0.1f, 0.1f, 0.12f), new Color(0.45f, 0.06f, 0.04f), k * k * pulse), 1f);
                Tint(bombEdge, Color.Lerp(new Color(0.3f, 0.3f, 0.34f), new Color(1f, 0.3f, 0.15f), k * pulse), 1f);
                Tint(shine, Color.white, 0.35f);
                Tint(cap, new Color(0.5f, 0.5f, 0.55f), 1f);
                Tint(glow, new Color(1f, 0.2f, 0.1f), 0.08f + 0.35f * k * k * pulse);
                s.Shake(t, 0.06f * k * k * pulse);
                if (t < BoomAt) return;
                // ───── 爆発の瞬間 ─────
                boomed = true;
                KillSound(0.45f);
                Clink(0.4f);
                if (roleRenderer != null) roleRenderer.enabled = true;
                foreach (var sr in new[] { bomb, bombEdge, shine, cap, spark, sparkCore, glow }) sr.color = Color.clear;
                foreach (var sr in fuse) sr.color = Color.clear;
                foreach (var b in sparks) b.Sr.color = Color.clear;
            }
            var d0 = t - BoomAt;
            // 白い光 → 色の光
            Tint(flash, d0 < 0.06f ? Color.white : Color.Lerp(Color.white, palette[0], Mathf.Clamp01((d0 - 0.06f) * 6f)), Mathf.Clamp01(0.95f - d0 * 4.5f));
            s.Shake(t, 0.9f * Mathf.Exp(-d0 * 7f));
            // 役職名: 大きく出て、跳ねて元の大きさへ
            var punch = 1f + 0.45f * Mathf.Exp(-d0 * 9f) * Mathf.Cos(d0 * 22f);
            rt.localScale = roleScale * punch;
            // 芯の火の玉
            var cs = s.H * (0.25f + 0.5f * Ease(Mathf.Clamp01(d0 / 0.35f)));
            Size(core, cs, cs);
            Tint(core, Color.Lerp(hot, palette[0], Mathf.Clamp01(d0 * 3f)), Mathf.Clamp01(1f - d0 * 1.6f));
            // 衝撃の輪 (少しずつ遅れて 3 重)
            for (var i = 0; i < rings.Count; i++)
            {
                var rk = Mathf.Clamp01((d0 - i * 0.07f) / (0.55f + 0.15f * i));
                var rs = s.H * (0.1f + (1.1f + 0.35f * i) * Ease(rk));
                Size(rings[i], rs, rs);
                Tint(rings[i], i == 0 ? hot : Pick(i + 1), d0 >= i * 0.07f ? 0.9f * (1f - rk) : 0f);
            }
            // 光の筋: 絵の具をはじいたように放射状に飛んで、細くなって消える
            foreach (var b in streaks)
            {
                var k = Mathf.Clamp01((d0 - b.Delay) / 0.6f);
                if (k <= 0f || k >= 1f) { b.Sr.color = Color.clear; continue; }
                var e = Ease(k);
                var len = b.Len * (0.4f + 1.2f * Mathf.Sin(k * Mathf.PI));
                var head = s.H * 0.05f + b.Speed * e;
                var mid = head - len * 0.5f;
                Move(b.Sr, x0 + Mathf.Cos(b.A) * mid, y0 + Mathf.Sin(b.A) * mid);
                b.Sr.transform.localRotation = Quaternion.Euler(0f, 0f, b.A * Mathf.Rad2Deg + 180f); // 先を外へ (太い根元が内側)
                Size(b.Sr, len, b.Size * (1f - 0.6f * k));
                Tint(b.Sr, Color.Lerp(hot, b.Col, Mathf.Clamp01(k * 2.5f)), 1f - k * k);
            }
            // 火の粉: 飛び散って、重さで落ちながらまたたく
            foreach (var b in embers)
            {
                var vx = Mathf.Cos(b.A) * b.Speed * 1.2f;
                var vy = Mathf.Sin(b.A) * b.Speed + s.H * 0.15f;
                var slow = (1f - Mathf.Exp(-d0 * 2.5f)) / 2.5f;
                var px = x0 + vx * slow;
                var py = y0 + vy * slow - s.H * 0.12f * d0 * d0;
                Move(b.Sr, px, py);
                var tw = 0.5f + 0.5f * Mathf.Sin(t * 14f + b.Phase * 3f);
                var sz = s.H * b.Size * (0.6f + 0.4f * tw);
                Size(b.Sr, sz, sz);
                Tint(b.Sr, b.Col, Mathf.Clamp01(1.3f - d0 * 0.55f) * (0.4f + 0.6f * tw));
            }
            // 煙: ゆっくりふくらんで上へ流れ、消える
            foreach (var b in smoke)
            {
                var k = Mathf.Clamp01(d0 / 2.2f);
                var r = s.H * 0.05f + b.Speed * Ease(Mathf.Clamp01(d0 / 0.8f)) + s.H * 0.03f * d0;
                Move(b.Sr, x0 + Mathf.Cos(b.A) * r * 1.4f, y0 + Mathf.Sin(b.A) * r + s.H * 0.04f * d0);
                var sz = b.Size * (0.5f + 0.7f * Ease(k));
                Size(b.Sr, sz, sz);
                Tint(b.Sr, new Color(0.18f, 0.14f, 0.13f), d0 < 0.12f ? 0f : 0.55f * (1f - k));
            }
        };
    }
}
