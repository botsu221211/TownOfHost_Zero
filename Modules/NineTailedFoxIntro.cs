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
/// 九尾の狐を引いたホストの役職の発表の演出 (TOH_Zero)。月夜の狐火:
///   0.0 秒  藍色の夜空に、大きな月。足もとに薄い霧
///   0.2 秒  青い狐火が 3 つ、役職名のまわりを尾を引いて回る (ゆらゆら明滅する)
///   1.2 秒  狐火が役職名に吸い込まれ、1.4 秒で燃え上がる。役職名の後ろから炎 (ぼかした光の粒) が立ち昇り、火の粉が舞う
/// まれに (10 回に 1 回): 狐火が 9 つ
/// </summary>
public static class NineTailedFoxIntro
{
    private const float FireIn = 0.2f, DiveAt = 1.2f, IgniteAt = 1.4f;
    private const int TrailLength = 5, FlameCount = 40, EmberCount = 14;
    private static readonly Color FoxBlue = new(0.35f, 0.75f, 1f), Orange = new(1f, 0.55f, 0.15f);

    public static void TryPlay(IntroCutscene intro) => Play(intro, r => r == CustomRoles.NineTailedFox, nameof(NineTailedFoxIntro), Build);

    private sealed class Wisp
    {
        public SpriteRenderer Glow, Core;
        public SpriteRenderer[] Trail;
        public float Angle;
    }
    private sealed class Ember
    {
        public SpriteRenderer Sr;
        public float Born, Life, X, Drift;
    }

    private static Action<float> Build(IntroStage s)
    {
        var x0 = s.Role.x;
        var y0 = s.Role.y;
        var z = s.BgZ;
        var sky = s.Quad("Sky", Tex(4, 64, (_, y) => 1f), s.C.x, s.C.y, z, s.W, s.H);
        var soft = Soft();
        var moonHalo = s.Quad("MoonHalo", soft, s.C.x + s.W * 0.3f, s.C.y + s.H * 0.27f, z - 0.01f, s.H * 0.6f, s.H * 0.6f);
        var moon = s.Quad("Moon", Disc(), s.C.x + s.W * 0.3f, s.C.y + s.H * 0.27f, z - 0.012f, s.H * 0.2f, s.H * 0.2f);
        var mist = s.Quad("Mist", Tex(64, 32, (x, y) => Mathf.Clamp01(0.5f - y) * (1f - 4f * x * x)), s.C.x, s.C.y - s.H * 0.38f, z - 0.015f, s.W * 1.2f, s.H * 0.35f);
        var glow = s.Quad("Glow", soft, x0, y0, z - 0.02f, s.HalfW * 4f + s.H * 0.1f, s.HalfH * 6f + s.H * 0.1f);
        // 炎: ぼかした光の粒が役職名の下から昇り、小さくなりながら 白っぽい黄 → 橙 → 赤 と変わって消える
        var flames = new List<Ember>();
        for (var i = 0; i < FlameCount; i++)
            flames.Add(new Ember { Sr = s.Quad("Flame", soft, x0, y0, z - 0.03f - i * 0.0002f, 0.1f, 0.1f), Born = IgniteAt + s.R() * 0.5f });
        var embers = new List<Ember>();
        var disc = Disc();
        for (var i = 0; i < EmberCount; i++)
            embers.Add(new Ember { Sr = s.Quad("Ember", disc, x0, y0, s.RoleZ - 0.05f, 0.04f, 0.04f), Born = IgniteAt + 0.1f * i });
        // 狐火
        var count = s.R() < 0.1f ? 9 : 3;
        var wisps = new List<Wisp>();
        for (var i = 0; i < count; i++)
        {
            var w = new Wisp { Angle = Mathf.PI * 2f * i / count, Trail = new SpriteRenderer[TrailLength] };
            for (var k = 0; k < TrailLength; k++) w.Trail[k] = s.Quad("Trail", soft, x0, y0, s.RoleZ - 0.06f, 0.1f, 0.1f);
            w.Glow = s.Quad("WispGlow", soft, x0, y0, s.RoleZ - 0.07f, s.H * 0.09f, s.H * 0.09f);
            w.Core = s.Quad("WispCore", disc, x0, y0, s.RoleZ - 0.08f, s.H * 0.022f, s.H * 0.022f);
            wisps.Add(w);
        }
        var flash = s.Quad("Flash", Solid(), s.C.x, s.C.y, s.RoleZ - 0.5f, s.W, s.H);
        var rx = s.HalfW * 1.35f + s.H * 0.05f;
        var ry = s.HalfH * 2.6f + s.H * 0.04f;
        var ignited = false;

        Vector2 WispPos(Wisp w, float t)
        {
            // だんだん速く回り、DiveAt から真ん中へ吸い込まれる
            var a = w.Angle + t * (1.6f + t * 0.8f);
            var dive = 1f - Ease((t - DiveAt) / (IgniteAt - DiveAt));
            var bob = Mathf.Sin(t * 3f + w.Angle * 2f) * s.H * 0.01f;
            return new Vector2(x0 + Mathf.Cos(a) * rx * dive, y0 + Mathf.Sin(a) * ry * dive + bob);
        }

        return t =>
        {
            var k = Ease(t / 0.4f);
            sky.color = new Color(0.03f, 0.04f, 0.12f, 1f);
            Tint(moonHalo, new Color(1f, 0.95f, 0.8f), 0.25f * k);
            Tint(moon, new Color(1f, 0.97f, 0.88f), 0.95f * k);
            Tint(mist, new Color(0.5f, 0.55f, 0.8f), 0.18f * k);
            // 狐火
            var fireK = Ease((t - FireIn) / 0.4f);
            foreach (var w in wisps)
            {
                var p = WispPos(w, t);
                var alive = t < IgniteAt ? fireK : 0f;
                var flick = 0.8f + 0.2f * Mathf.Sin(t * 23f + w.Angle * 5f);
                Move(w.Glow, p.x, p.y);
                Move(w.Core, p.x, p.y);
                Tint(w.Glow, FoxBlue, 0.75f * alive * flick);
                Tint(w.Core, new Color(0.9f, 0.97f, 1f), alive);
                for (var i = 0; i < TrailLength; i++)
                {
                    var q = WispPos(w, t - 0.04f * (i + 1));
                    Move(w.Trail[i], q.x, q.y);
                    var size = s.H * 0.05f * (1f - i / (float)TrailLength);
                    Size(w.Trail[i], size, size);
                    Tint(w.Trail[i], FoxBlue, 0.4f * alive * (1f - i / (float)TrailLength));
                }
            }
            // 燃え上がる
            if (!ignited && t >= IgniteAt)
            {
                ignited = true;
                KillSound(0.55f);
            }
            var since = t - IgniteAt;
            var burn = since < 0f ? 0f : Ease(since / 0.35f);
            flash.color = new Color(1f, 0.75f, 0.4f, since >= 0f ? 0.45f * (1f - Mathf.Clamp01(since / 0.3f)) : 0f);
            s.Shake(t, since >= 0f ? 0.6f * (1f - Mathf.Clamp01(since / 0.3f)) : 0f);
            Tint(glow, Orange, 0.45f * burn + (t < IgniteAt ? 0.15f * fireK : 0f));
            // 燃え上がった直後は大きく、その後は落ち着いた炎
            var surge = since < 0f ? 0f : 1f + 0.6f * Mathf.Exp(-since * 3f);
            foreach (var f in flames)
            {
                if (t < f.Born) { f.Sr.color = Color.clear; continue; }
                if (f.Life <= 0f || t - f.Born > f.Life)
                {
                    f.Born = t;
                    f.Life = 0.55f + 0.35f * s.R();
                    // 真ん中ほど多く出る (炎の形が山になる)
                    var u = (s.R() + s.R()) - 1f;
                    f.X = x0 + u * s.HalfW * 1.05f;
                    f.Drift = -u * s.HalfW * 0.25f; // 少し真ん中へ寄りながら昇る
                }
                var a = (t - f.Born) / f.Life;
                var size = s.H * 0.13f * surge * (1f - a * 0.75f);
                Size(f.Sr, size, size * 1.25f);
                Move(f.Sr, f.X + f.Drift * a + Mathf.Sin(t * 6f + f.X * 9f) * s.H * 0.006f, y0 - s.HalfH * 1.2f + a * (s.HalfH * 2.2f + s.H * 0.12f) * surge);
                var col = a < 0.35f ? Color.Lerp(new Color(1f, 0.93f, 0.65f), new Color(1f, 0.55f, 0.12f), a / 0.35f)
                    : Color.Lerp(new Color(1f, 0.55f, 0.12f), new Color(0.85f, 0.15f, 0.05f), (a - 0.35f) / 0.65f);
                Tint(f.Sr, col, 0.42f * burn * Mathf.Sin(Mathf.Min(a * 4f, 1f) * Mathf.PI * 0.5f) * (1f - a));
            }
            // 火の粉: 昇りながら揺れて消える (消えたら下から出し直す)
            foreach (var e in embers)
            {
                if (t < e.Born) { e.Sr.color = Color.clear; continue; }
                if (e.Life <= 0f || t - e.Born > e.Life)
                {
                    e.Born = t;
                    e.Life = 0.8f + 0.7f * s.R();
                    e.X = x0 + (s.R() - 0.5f) * s.HalfW * 2.2f;
                    e.Drift = (s.R() - 0.5f) * s.H * 0.1f;
                }
                var a = (t - e.Born) / e.Life;
                Move(e.Sr, e.X + e.Drift * a + Mathf.Sin(t * 7f + e.X) * s.H * 0.008f, y0 - s.HalfH + a * s.H * 0.3f);
                Tint(e.Sr, new Color(1f, 0.7f, 0.25f), (1f - a) * burn);
            }
        };
    }
}
