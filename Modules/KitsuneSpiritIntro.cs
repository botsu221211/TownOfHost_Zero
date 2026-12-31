using System;
using System.Collections.Generic;
using UnityEngine;
using Mathf = TownOfHostZero.Modules.FastMath; // Unity の Mathf は遅いので (FastMath)

using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Modules.IntroKit;
using static TownOfHostZero.Modules.IntroStage;

namespace TownOfHostZero.Modules;

/// <summary>
/// 白狐を引いたホストの役職の発表の演出 (TOH_Zero)。月夜の鳥居と白い狐火:
///   0.0 秒  深い夜。役職名の後ろに大きな月が浮かぶ
///   0.15 秒 役職名を囲むように、朱色の鳥居が下からすっと浮かび上がる
///   0.65 秒 鳥居の外側に、白い狐火が左右 1 対ずつ、内から外へ灯っていく (4 対)
///   1.5 秒  役職名の後ろが白く光り、光の輪が広がる。白い光の粒がゆっくり昇り続ける
/// 役職名の下には自分の姿が出るので、そこには何も置かない (鳥居の柱は背景として下まで伸びる)
/// まれに (10 回に 1 回): 鳥居が金色
/// </summary>
public static class KitsuneSpiritIntro
{
    private const float MoonIn = 0.5f, ToriiAt = 0.15f, ToriiTime = 0.55f, FireAt = 0.65f, FireGap = 0.17f, PulseAt = 1.5f;
    private const int FirePairs = 4, MoteCount = 16;
    private static readonly Color Vermilion = new(0.82f, 0.2f, 0.12f), Gold = new(0.95f, 0.75f, 0.3f), Ghost = new(0.8f, 0.95f, 1f);

    public static void TryPlay(IntroCutscene intro) => Play(intro, r => r == CustomRoles.KitsuneSpirit, nameof(KitsuneSpiritIntro), Build);

    private sealed class Fire
    {
        public SpriteRenderer Glow, Core;
        public float X, Y, At, Phase;
    }
    private sealed class Mote
    {
        public SpriteRenderer Sr;
        public float X, Phase, Speed, Size;
    }

    /// <summary>鳥居の笠木: 横長の板で、両端が少し反り上がる</summary>
    private static Texture2D Kasagi() => Tex(256, 40, (x, y) =>
    {
        var u = x * 2f; // -1 〜 1
        var lift = Mathf.Pow(Mathf.Abs(u), 4f) * 0.32f; // 両端の反り
        var center = -0.12f + lift;
        var half = 0.2f + 0.06f * (1f - Mathf.Abs(u));
        var a = Mathf.Clamp01((half - Mathf.Abs(y - center)) * 60f);
        return a * Mathf.Clamp01((0.5f - Mathf.Abs(x)) * 120f);
    });

    private static Action<float> Build(IntroStage s)
    {
        var x0 = s.Role.x;
        var y0 = s.Role.y;
        var z = s.BgZ;
        var top = s.C.y + s.H / 2f;
        var bottom = s.C.y - s.H / 2f;
        var golden = s.R() < 0.1f;
        var toriiColor = golden ? Gold : Vermilion;

        var sky = s.Backdrop(new Color(0.02f, 0.05f, 0.08f, 1f));
        var soft = Soft();
        var disc = Disc();
        // 月 (役職名の後ろ)
        var moonD = s.H * 0.46f;
        var moonHalo = s.Quad("MoonHalo", soft, x0, y0 + s.H * 0.04f, z - 0.01f, moonD * 2.4f, moonD * 2.4f);
        var moon = s.Quad("Moon", disc, x0, y0 + s.H * 0.04f, z - 0.012f, moonD, moonD);

        // 鳥居 (役職名を囲む)
        var span = Mathf.Max(s.HalfW * 2.6f, s.H * 0.5f);
        var beamY = Mathf.Min(y0 + s.HalfH + 0.95f, top - 0.35f);
        var pillarW = s.H * 0.032f;
        var pillarH = beamY - bottom;
        var solid = Solid();
        var kasagi = s.Quad("Kasagi", Kasagi(), x0, beamY, z - 0.022f, span * 1.42f, span * 1.42f * 40f / 256f);
        var nukiY = beamY - s.H * 0.085f;
        var nuki = s.Quad("Nuki", solid, x0, nukiY, z - 0.021f, span * 1.16f, s.H * 0.022f);
        var gaku = s.Quad("Gakuzuka", solid, x0, (beamY + nukiY) / 2f, z - 0.021f, s.H * 0.03f, s.H * 0.07f);
        var pillarL = s.Quad("PillarL", solid, x0 - span / 2f, bottom + pillarH / 2f, z - 0.02f, pillarW, pillarH);
        var pillarR = s.Quad("PillarR", solid, x0 + span / 2f, bottom + pillarH / 2f, z - 0.02f, pillarW, pillarH);
        var torii = new[] { kasagi, nuki, gaku, pillarL, pillarR };
        var toriiBase = new Vector3[torii.Length];
        for (var i = 0; i < torii.Length; i++) toriiBase[i] = torii[i].transform.localPosition;

        // 白い狐火: 鳥居の外側に、内から外へ・少しずつ下がる
        var fires = new List<Fire>();
        for (var i = 0; i < FirePairs; i++)
            foreach (var side in new[] { -1f, 1f })
            {
                var fx = x0 + side * (span / 2f + s.H * 0.13f + i * s.H * 0.13f);
                var fy = y0 + s.H * 0.12f - i * s.H * 0.07f;
                fires.Add(new Fire
                {
                    X = fx, Y = fy, At = FireAt + i * FireGap, Phase = s.R() * 10f,
                    Glow = s.Quad("FireGlow", soft, fx, fy, z - 0.03f, s.H * 0.11f, s.H * 0.11f),
                    Core = s.Quad("FireCore", soft, fx, fy, z - 0.031f, s.H * 0.035f, s.H * 0.045f),
                });
            }
        // 光の粒
        var motes = new List<Mote>();
        for (var i = 0; i < MoteCount; i++)
            motes.Add(new Mote
            {
                Sr = s.Quad("Mote", soft, x0, y0, z - 0.025f, 0.05f, 0.05f),
                X = s.C.x + (s.R() - 0.5f) * s.W * 0.95f, Phase = s.R(), Speed = 0.08f + 0.07f * s.R(), Size = s.H * (0.015f + 0.02f * s.R()),
            });
        var pulseGlow = s.Quad("PulseGlow", soft, x0, y0, z - 0.04f, s.HalfW * 3.4f + s.H * 0.1f, s.HalfH * 5f + s.H * 0.1f);
        var ring = s.Quad("Ring", Ring(0.008f), x0, y0, z - 0.041f, 0.1f, 0.1f);
        var lit = 0;
        var pulsed = false;

        return t =>
        {
            sky.color = new Color(0.02f, 0.05f, 0.08f, 1f);
            // 月
            var mk = Ease(t / MoonIn);
            Tint(moonHalo, new Color(0.75f, 0.9f, 1f), 0.22f * mk);
            Tint(moon, new Color(0.93f, 0.97f, 1f), 0.16f * mk);
            // 鳥居: 下から少し浮かび上がりながら現れる
            var tk = Ease((t - ToriiAt) / ToriiTime);
            for (var i = 0; i < torii.Length; i++)
            {
                var b = toriiBase[i];
                torii[i].transform.localPosition = new Vector3(b.x, b.y - (1f - tk) * s.H * 0.06f, b.z);
                Tint(torii[i], i < 3 && !golden ? toriiColor * 0.95f : toriiColor, tk);
            }
            // 狐火: ぽっと灯って (少し大きく光ってから落ち着く)、ゆらゆら揺れる
            var n = 0;
            foreach (var f in fires)
            {
                var k = t - f.At;
                if (k < 0f) { f.Glow.color = f.Core.color = Color.clear; continue; }
                n++;
                var pop = 1f + 0.8f * Mathf.Exp(-k * 7f);
                var flick = 0.85f + 0.15f * Mathf.Sin(t * 17f + f.Phase * 3f);
                var bob = Mathf.Sin(t * 2.2f + f.Phase) * s.H * 0.012f;
                Move(f.Glow, f.X, f.Y + bob);
                Move(f.Core, f.X, f.Y + bob + s.H * 0.004f);
                var g = s.H * 0.11f * pop;
                Size(f.Glow, g, g);
                Size(f.Core, s.H * 0.03f, s.H * 0.042f * (1f + 0.1f * Mathf.Sin(t * 11f + f.Phase)));
                var a = Ease(k / 0.15f);
                Tint(f.Glow, Ghost, 0.55f * a * flick);
                Tint(f.Core, Color.white, a);
            }
            if (n / 2 > lit) { lit = n / 2; Clink(0.12f + 0.04f * lit); }
            // 白い光の脈と輪
            if (!pulsed && t >= PulseAt) { pulsed = true; Clink(0.45f); KillSound(0.3f); }
            var since = t - PulseAt;
            var pk = since < 0f ? 0f : Mathf.Clamp01(since / 0.7f);
            Tint(pulseGlow, Ghost, since < 0f ? 0f : 0.25f + 0.45f * Mathf.Exp(-since * 4f));
            var rs = s.HalfW * 2.2f + s.H * 0.7f * Ease(pk);
            Size(ring, rs, rs);
            Tint(ring, Ghost, since < 0f ? 0f : 0.8f * (1f - pk));
            // 光の粒: ゆっくり昇る
            foreach (var m in motes)
            {
                var k = Mathf.Repeat(m.Phase + t * m.Speed, 1f);
                Move(m.Sr, m.X + Mathf.Sin(t * 1.3f + m.Phase * 9f) * s.W * 0.012f, bottom + k * s.H);
                Size(m.Sr, m.Size, m.Size);
                Tint(m.Sr, Ghost, 0.35f * Mathf.Sin(k * Mathf.PI) * Ease(t / 0.6f));
            }
        };
    }
}
