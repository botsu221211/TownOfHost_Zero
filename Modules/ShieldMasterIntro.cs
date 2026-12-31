using System;
using System.Collections.Generic;
using UnityEngine;
using Mathf = TownOfHostZero.Modules.FastMath; // Unity の Mathf は遅いので (FastMath)

using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Modules.IntroKit;
using static TownOfHostZero.Modules.IntroStage;

namespace TownOfHostZero.Modules;

/// <summary>
/// シールドマスターを引いたホストの役職の発表の演出 (TOH_Zero)。「私にその手は通じないぞ」:
///   0.0 秒  夜の紺の地。役職名を囲むように、六角形の光の障壁 (バリア) が真ん中から外へ広がって張られる
///   0.75 秒〜 外から赤い三日月の斬撃が 3 回、角度を変えて飛んでくる。障壁に当たった所で、
///           六角形の波紋が広がり、斬撃は砕けて火花になる (障壁は一瞬強く光って揺れる)
///   1.9 秒  障壁が一度だけ大きく脈打って、落ち着いて静かにきらめく
/// まれに (10 回に 1 回): 金の障壁
/// </summary>
public static class ShieldMasterIntro
{
    private const float FormTime = 0.55f, SettleAt = 1.9f, Fly = 0.2f;
    private static readonly float[] HitAt = { 0.75f, 1.12f, 1.48f };
    /// <summary>斬撃が来る方向 (度。0 = 右)</summary>
    private static readonly float[] HitAngle = { 160f, 25f, 215f };
    private const int SparksPerHit = 12;

    public static void TryPlay(IntroCutscene intro) =>
        Play(intro, r => r == CustomRoles.ShieldMaster, nameof(ShieldMasterIntro), Build);

    /// <summary>六角形の網の、線までの近さ (0 〜 1)。p は網の目の大きさを 1 とした座標</summary>
    private static float HexLine(float px, float py, float width)
    {
        const float ry = 1.7320508f;
        float ax = Mod(px, 1f) - 0.5f, ay = Mod(py, ry) - ry / 2f;
        float bx = Mod(px - 0.5f, 1f) - 0.5f, by = Mod(py - ry / 2f, ry) - ry / 2f;
        float gx, gy;
        if (ax * ax + ay * ay < bx * bx + by * by) { gx = ax; gy = ay; } else { gx = bx; gy = by; }
        gx = Mathf.Abs(gx); gy = Mathf.Abs(gy);
        var d = Mathf.Max(gx * 0.5f + gy * 0.8660254f, gx);
        return Mathf.Clamp01(1f - Mathf.Abs(d - 0.5f) / width);
    }
    private static float Mod(float a, float b) => a - b * Mathf.Floor(a / b);

    /// <summary>障壁: 丸い中に六角形の網。縁ほど明るい (球の縁が光るように)</summary>
    private static Texture2D BarrierTexture() => Tex(384, 384, (x, y) =>
    {
        var r = Mathf.Sqrt(x * x + y * y) / 0.47f;
        if (r >= 1f) return 0f;
        var edge = Mathf.Clamp01((1f - r) * 40f);
        var fres = Mathf.Pow(r, 5f);
        // 縁に近いほど網の目を細かく見せて、丸みを出す
        var k = 1f + 0.6f * fres;
        var hex = HexLine(x * 14f * k, y * 14f * k, 0.09f);
        return edge * Mathf.Clamp01(0.06f + hex * (0.22f + 0.5f * fres) + fres * 0.75f);
    });

    /// <summary>三日月の斬撃 (右へ飛ぶ向き。先が太く、両端は細くとがる)</summary>
    private static Texture2D SlashTexture() => Tex(256, 128, (x, y) =>
    {
        // 中心 (-0.35, 0) の円の、半径 0.6 前後の弧
        var dx = (x + 0.35f) * 1f;
        var dy = y * 2f;
        var r = Mathf.Sqrt(dx * dx + dy * dy);
        var ang = Mathf.Atan2(dy, dx);
        var along = Mathf.Clamp01(1f - Mathf.Abs(ang) / 1.25f);     // 真ん中ほど 1
        var thick = 0.09f * along;
        var band = Mathf.Clamp01(1f - Mathf.Abs(r - 0.6f) / Mathf.Max(thick, 0.001f));
        return band * along;
    });

    private sealed class Spark { public SpriteRenderer Sr; public float X, Y, Vx, Vy, At, Life; }

    private static Action<float> Build(IntroStage s)
    {
        var gold = s.R() < 0.1f;
        var x0 = s.Role.x;
        var y0 = s.Role.y;
        var z = s.BgZ;
        var bgTop = new Color(0.02f, 0.04f, 0.1f);
        var main = gold ? new Color(1f, 0.78f, 0.3f) : new Color(0.35f, 0.75f, 1f);
        var hot = gold ? new Color(1f, 0.95f, 0.75f) : new Color(0.8f, 0.95f, 1f);
        var slashColor = new Color(1f, 0.22f, 0.25f);
        var bg = s.Backdrop(bgTop);
        var soft = Soft();
        var glow = s.Quad("Glow", soft, x0, y0, z - 0.01f, s.H, s.H);
        var size = s.H * 0.78f;
        var barrier = s.Quad("Barrier", BarrierTexture(), x0, y0, z - 0.02f, size, size);
        var ring = s.Quad("FormRing", Ring(0.006f), x0, y0, z - 0.025f, 0.1f, 0.1f);
        var ripple = Ring(0.02f);
        var ripples = new List<SpriteRenderer>();
        var flashes = new List<SpriteRenderer>();
        var slashes = new List<SpriteRenderer>();
        var slashTex = SlashTexture();
        for (var i = 0; i < HitAt.Length; i++)
        {
            ripples.Add(s.Quad("Ripple", ripple, x0, y0, z - 0.03f, 0.1f, 0.1f));
            flashes.Add(s.Quad("Flash", soft, x0, y0, z - 0.035f, 0.1f, 0.1f));
            slashes.Add(s.Quad("Slash", slashTex, x0, y0, z - 0.04f, s.H * 0.3f, s.H * 0.15f));
        }
        var disc = Disc();
        var sparks = new List<Spark>();
        for (var h = 0; h < HitAt.Length; h++)
        {
            var a = HitAngle[h] * Mathf.Deg2Rad;
            var hx = x0 + Mathf.Cos(a) * size * 0.47f;
            var hy = y0 + Mathf.Sin(a) * size * 0.47f;
            for (var i = 0; i < SparksPerHit; i++)
            {
                // 障壁の外向きへ、扇に散る
                var sa = a + (s.R() - 0.5f) * 2.2f;
                var sp = s.H * (0.35f + 0.55f * s.R());
                sparks.Add(new Spark
                {
                    Sr = s.Quad("Spark", disc, hx, hy, z - 0.05f, 0.02f, 0.02f),
                    X = hx, Y = hy, Vx = Mathf.Cos(sa) * sp, Vy = Mathf.Sin(sa) * sp,
                    At = HitAt[h], Life = 0.35f + 0.3f * s.R(),
                });
            }
        }
        var hits = 0;
        var formed = false;

        return t =>
        {
            bg.color = bgTop;
            // 障壁が真ん中から広がって張られる
            var f = Mathf.Clamp01(t / FormTime);
            var grow = Ease(f);
            if (!formed && f >= 1f) { formed = true; Clink(0.25f); }
            var lastHit = hits > 0 ? HitAt[hits - 1] : -9f;
            var hitPulse = hits > 0 ? Mathf.Exp(-(t - lastHit) * 9f) : 0f;
            var settle = t >= SettleAt ? Mathf.Exp(-(t - SettleAt) * 4f) * Mathf.Clamp01((t - SettleAt) * 12f) : 0f;
            var bs = size * (0.15f + 0.85f * grow) * (1f + 0.04f * settle + 0.015f * hitPulse);
            Size(barrier, bs, bs);
            Tint(barrier, main, Mathf.Clamp01(0.55f * grow + 0.08f * Mathf.Sin(t * 5f) + 0.45f * hitPulse + 0.3f * settle));
            Tint(glow, main, 0.12f + 0.18f * grow + 0.25f * hitPulse + 0.2f * settle);
            // 張られる時の細い輪
            var rs = size * (0.2f + 0.9f * grow);
            Size(ring, rs, rs);
            Tint(ring, hot, f >= 1f ? Mathf.Max(0f, 0.8f - (t - FormTime) * 3f) : 0.8f);
            s.Shake(t, 0.25f * hitPulse);
            // 斬撃: 外から障壁へ飛んできて、当たると消える
            while (hits < HitAt.Length && t >= HitAt[hits]) { hits++; Clink(0.3f); KillSound(0.2f); }
            for (var i = 0; i < HitAt.Length; i++)
            {
                var a = HitAngle[i] * Mathf.Deg2Rad;
                var dx = Mathf.Cos(a);
                var dy = Mathf.Sin(a);
                var k = (t - (HitAt[i] - Fly)) / Fly;
                if (k < 0f || k > 1f) { slashes[i].color = Color.clear; }
                else
                {
                    var dist = Mathf.Lerp(s.HalfW * 1.2f, size * 0.5f, Ease(k));
                    Move(slashes[i], x0 + dx * dist, y0 + dy * dist);
                    // 三日月の膨らみを障壁の方へ向ける (中心へ向かって飛ぶ)
                    slashes[i].transform.localRotation = Quaternion.Euler(0f, 0f, HitAngle[i] + 180f);
                    Tint(slashes[i], slashColor, 0.95f);
                }
                // 当たった所: 光と、六角形の波紋の輪
                var hx = x0 + dx * size * 0.47f;
                var hy = y0 + dy * size * 0.47f;
                var rk = (t - HitAt[i]) / 0.5f;
                if (rk < 0f || rk > 1f) { ripples[i].color = Color.clear; flashes[i].color = Color.clear; continue; }
                var rr = size * (0.08f + 0.6f * Ease(rk));
                Move(ripples[i], hx, hy);
                Size(ripples[i], rr, rr);
                Tint(ripples[i], hot, 0.9f * (1f - rk));
                var fr = size * 0.35f * (1f - rk * 0.5f);
                Move(flashes[i], hx, hy);
                Size(flashes[i], fr, fr);
                Tint(flashes[i], hot, 0.8f * (1f - rk) * (1f - rk));
            }
            // 火花: 外へ散って、少し落ちながら消える
            foreach (var p in sparks)
            {
                var d = t - p.At;
                if (d < 0f || d > p.Life) { p.Sr.color = Color.clear; continue; }
                var u = d / p.Life;
                Move(p.Sr, p.X + p.Vx * d, p.Y + p.Vy * d - s.H * 0.8f * d * d);
                var sz = s.H * 0.011f * (1f - u);
                Size(p.Sr, sz, sz);
                Tint(p.Sr, u < 0.3f ? Color.white : new Color(1f, 0.55f, 0.35f), 1f - u);
            }
        };
    }
}
