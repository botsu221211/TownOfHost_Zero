using System;
using System.Collections.Generic;
using UnityEngine;
using Mathf = TownOfHostZero.Modules.FastMath; // Unity の Mathf は遅いので (FastMath)
using V2 = System.Numerics.Vector2;

using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Modules.IntroKit;
using static TownOfHostZero.Modules.IntroStage;

namespace TownOfHostZero.Modules;

/// <summary>
/// ブリザードを引いたホストの役職の発表の演出 (TOH_Zero)。白銀の世界:
///   0.0 秒  冷たい紺の空に、雪が斜めに吹きつける (だんだん強くなる)
///   0.3 秒  役職名の後ろで、氷の結晶の 6 本の腕が真ん中から伸びていく
///   1.1 秒  結晶が完成して「キン」と光る。白い吹雪が一瞬画面を覆い、画面の四隅に霜が付く
///   その後  結晶はゆっくり回り続け、雪は弱まる
/// まれに (10 回に 1 回): 雪の代わりに小さな雪だるまの顔 (・・) が混ざる
/// </summary>
public static class BlizzardIntro
{
    private const float GrowAt = 0.3f, GrowTime = 0.8f, FreezeAt = 1.1f;
    private const int SnowCount = 40;
    private static readonly Color Ice = new(0.7f, 0.9f, 1f);

    public static void TryPlay(IntroCutscene intro) => Play(intro, r => r == CustomRoles.Blizzard, nameof(BlizzardIntro), Build);

    private sealed class Flake
    {
        public SpriteRenderer Sr;
        public float X, Y, Speed, Size, Phase;
    }

    /// <summary>雪の結晶: 6 本の腕。腕には 2 組の枝。grow (0〜1) は腕の長さ</summary>
    private static Texture2D Crystal() => Tex(256, 256, (x, y) =>
    {
        var p = new V2(x, y);
        var best = 0f;
        for (var i = 0; i < 6; i++)
        {
            var a = i * Mathf.PI / 3f + Mathf.PI / 2f;
            var dir = new V2(Mathf.Cos(a), Mathf.Sin(a));
            var tip = dir * 0.46f;
            best = Mathf.Max(best, Line(p, V2.Zero, tip, 0.016f));
            foreach (var at in new[] { 0.22f, 0.34f })
            {
                var root = dir * at;
                var len = at < 0.3f ? 0.11f : 0.08f;
                foreach (var side in new[] { -1f, 1f })
                {
                    var ba = a + side * Mathf.PI / 3.2f;
                    best = Mathf.Max(best, Line(p, root, root + new V2(Mathf.Cos(ba), Mathf.Sin(ba)) * len, 0.011f));
                }
            }
        }
        // 真ん中の六角形の板
        var r = p.Length();
        var ang = Mathf.Repeat(Mathf.Atan2(p.Y, p.X) + Mathf.PI / 6f, Mathf.PI / 3f) - Mathf.PI / 6f;
        var hex = r * Mathf.Cos(ang);
        best = Mathf.Max(best, Mathf.Clamp01((0.075f - hex) * 120f) * 0.75f);
        best = Mathf.Max(best, Mathf.Clamp01(1f - Mathf.Abs(hex - 0.075f) / 0.008f));
        return best;
    });

    private static float Line(V2 p, V2 a, V2 b, float width) =>
        Mathf.Clamp01((width - DistanceToSegment(p, a, b)) / width * 2f);

    private static Action<float> Build(IntroStage s)
    {
        var x0 = s.Role.x;
        var y0 = s.Role.y;
        var z = s.BgZ;
        var sky = s.Backdrop(new Color(0.03f, 0.07f, 0.14f, 1f));
        var soft = Soft();
        var cold = s.Quad("Cold", soft, x0, y0, z - 0.01f, s.H * 1.5f, s.H * 1.5f);
        var size = s.H * 0.62f;
        var crystalTex = Crystal();
        var glow = s.Quad("CrystalGlow", crystalTex, x0, y0, z - 0.02f, size * 1.06f, size * 1.06f);
        var crystal = s.Quad("Crystal", crystalTex, x0, y0, z - 0.021f, size, size);
        var ring = s.Quad("Ring", Ring(0.01f), x0, y0, z - 0.022f, size, size);
        // 四隅の霜
        var frostTex = Tex(128, 128, (x, y) =>
        {
            var d = Mathf.Sqrt((x + 0.5f) * (x + 0.5f) + (y + 0.5f) * (y + 0.5f));
            var n = Mathf.PerlinNoise(x * 14f + 5f, y * 14f + 9f);
            return Mathf.Clamp01((0.75f - d + n * 0.3f) * 3f);
        });
        var frosts = new List<SpriteRenderer>();
        var fs = s.H * 0.5f;
        for (var i = 0; i < 4; i++)
        {
            var sx = i % 2 == 0 ? -1f : 1f;
            var sy = i < 2 ? -1f : 1f;
            var f = s.Quad("Frost", frostTex, s.C.x + sx * (s.W / 2f - fs / 2f), s.C.y + sy * (s.H / 2f - fs / 2f), z - 0.03f, fs, fs);
            f.flipX = sx > 0f;
            f.flipY = sy > 0f;
            frosts.Add(f);
        }
        // 雪
        var disc = Disc();
        var funny = s.R() < 0.1f;
        var face = funny ? Tex(64, 64, (x, y) =>
        {
            var body = Mathf.Clamp01((0.48f - Mathf.Sqrt(x * x + y * y)) * 40f);
            var eye = Mathf.Min(Mathf.Sqrt((x + 0.15f) * (x + 0.15f) + (y - 0.08f) * (y - 0.08f)), Mathf.Sqrt((x - 0.15f) * (x - 0.15f) + (y - 0.08f) * (y - 0.08f)));
            return eye < 0.06f ? 0.15f : body;
        }) : null;
        var flakes = new List<Flake>();
        for (var i = 0; i < SnowCount; i++)
        {
            var big = funny && i % 8 == 0;
            flakes.Add(new Flake
            {
                Sr = s.Quad("Snow", big ? face : disc, x0, y0, s.RoleZ - 0.05f, 0.05f, 0.05f),
                X = s.R(), Y = s.R(), Speed = 0.5f + 0.6f * s.R(),
                Size = big ? s.H * 0.05f : s.H * (0.006f + 0.012f * s.R()), Phase = s.R() * 10f,
            });
        }
        var whiteout = s.Quad("Whiteout", Solid(), s.C.x, s.C.y, s.RoleZ - 0.5f, s.W, s.H);
        var frozen = false;

        return t =>
        {
            sky.color = new Color(0.03f, 0.07f, 0.14f, 1f);
            Tint(cold, new Color(0.3f, 0.55f, 0.9f), 0.3f);
            // 結晶が伸びる (真ん中から外へ: 大きさで見せる)
            var g = Ease((t - GrowAt) / GrowTime);
            var since = t - FreezeAt;
            var pulse = since >= 0f ? 1f + 0.08f * Mathf.Exp(-since * 6f) : 1f;
            var spin = t * 6f + (1f - g) * -60f;
            foreach (var sr in new[] { crystal, glow })
            {
                var k = sr == glow ? 1.06f : 1f;
                Size(sr, size * g * pulse * k, size * g * pulse * k);
                sr.transform.localRotation = Quaternion.Euler(0f, 0f, spin);
            }
            Tint(crystal, new Color(0.88f, 0.97f, 1f), 0.75f * Mathf.Clamp01(g * 3f));
            Tint(glow, Ice, (0.3f + (since >= 0f ? 0.5f * Mathf.Exp(-since * 3f) : 0f)) * Mathf.Clamp01(g * 3f));
            // 完成: キン
            if (!frozen && t >= FreezeAt)
            {
                frozen = true;
                Clink(0.55f);
                KillSound(0.35f);
            }
            var rk = since >= 0f ? Mathf.Clamp01(since / 0.6f) : 0f;
            Size(ring, size * (1f + rk * 0.8f), size * (1f + rk * 0.8f));
            Tint(ring, Ice, since >= 0f ? 0.8f * (1f - rk) : 0f);
            whiteout.color = new Color(0.92f, 0.97f, 1f, since >= 0f ? 0.7f * (1f - Mathf.Clamp01(since / 0.4f)) : 0f);
            s.Shake(t, since >= 0f ? 0.5f * (1f - Mathf.Clamp01(since / 0.25f)) : 0f);
            var fk = Ease(since / 0.5f);
            foreach (var f in frosts) Tint(f, new Color(0.85f, 0.95f, 1f), 0.55f * fk);
            // 雪: 結晶ができるまで強くなり、その後は弱まる
            var wind = t < FreezeAt ? 0.4f + 0.6f * Mathf.Clamp01(t / FreezeAt) : Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(since / 1f));
            foreach (var fl in flakes)
            {
                var k = Mathf.Repeat(fl.Y + t * fl.Speed * (0.4f + wind), 1f);
                var px = Mathf.Repeat(fl.X - k * 0.45f * wind, 1f);
                Move(fl.Sr, s.C.x + (px - 0.5f) * s.W, s.C.y + (0.5f - k) * s.H + Mathf.Sin(t * 3f + fl.Phase) * s.H * 0.01f);
                // 風が強い時は横に伸ばして、吹きつける感じに
                var stretch = 1f + 2.5f * wind * (fl.Size < s.H * 0.03f ? 1f : 0f);
                fl.Sr.transform.localScale = new Vector3(fl.Size * stretch, fl.Size, 1f);
                fl.Sr.transform.localRotation = Quaternion.Euler(0f, 0f, stretch > 1.5f ? 24f : 0f);
                Tint(fl.Sr, Color.white, 0.85f * Ease(t / 0.3f));
            }
        };
    }
}
