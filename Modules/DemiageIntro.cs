using System;
using System.Collections.Generic;
using UnityEngine;
using Mathf = TownOfHostZero.Modules.FastMath; // Unity の Mathf は遅いので (FastMath)

using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Modules.IntroKit;
using static TownOfHostZero.Modules.IntroStage;

namespace TownOfHostZero.Modules;

/// <summary>
/// ディミアージュを引いたホストの役職の発表の演出 (TOH_Zero)。「世界に新たな命を授けよう」:
///   0.0 秒  深い紫の闇。役職名の後ろに小さな光の種。まわりに細い輪が 2 本、逆向きにゆっくり回りながら現れる
///   0.2 秒〜 まわりから光の粒がうずを巻いて種へ吸い込まれていく
///   0.45 秒・0.85 秒 種が 2 回、心臓のように脈打つ (光が広がり、波紋)
///   1.25 秒 誕生: 強い光と衝撃の輪。命の粒 (紫と緑) が外へはじけて、ゆっくり舞い上がりながらまたたく
/// まれに (10 回に 1 回): 金の光 (創世)
/// </summary>
public static class DemiageIntro
{
    private const float BirthAt = 1.25f;
    private static readonly float[] BeatAt = { 0.45f, 0.85f };
    private const int InCount = 26, OutCount = 34;

    public static void TryPlay(IntroCutscene intro) =>
        Play(intro, r => r == CustomRoles.Demiage, nameof(DemiageIntro), Build);

    private sealed class Mote { public SpriteRenderer Sr; public float A, R, Spin, Delay, Speed, Size, Phase; public bool Green; }

    private static Action<float> Build(IntroStage s)
    {
        var gold = s.R() < 0.1f;
        var x0 = s.Role.x;
        var y0 = s.Role.y;
        var z = s.BgZ;
        var bgColor = new Color(0.04f, 0.01f, 0.07f);
        var main = gold ? new Color(1f, 0.8f, 0.35f) : new Color(0.66f, 0.38f, 0.95f);
        var life = gold ? new Color(1f, 0.95f, 0.7f) : new Color(0.5f, 1f, 0.72f);
        var core = gold ? new Color(1f, 0.98f, 0.85f) : new Color(0.95f, 0.88f, 1f);
        var bg = s.Backdrop(bgColor);
        var soft = Soft();
        var disc = Disc();
        var aura = s.Quad("Aura", soft, x0, y0, z - 0.01f, s.H, s.H);
        var seed = s.Quad("Seed", soft, x0, y0, z - 0.03f, 0.1f, 0.1f);
        var seedCore = s.Quad("SeedCore", disc, x0, y0, z - 0.035f, 0.1f, 0.1f);
        var ringA = s.Quad("RingA", Ring(0.004f), x0, y0, z - 0.02f, s.H * 0.55f, s.H * 0.55f);
        var ringB = s.Quad("RingB", Ring(0.003f), x0, y0, z - 0.021f, s.H * 0.72f, s.H * 0.72f);
        // 輪に刻み (小さな粒を輪の上に並べて、回すと模様に見える)
        var ticks = new List<(SpriteRenderer sr, float a, bool outer)>();
        for (var i = 0; i < 12; i++) ticks.Add((s.Quad("Tick", disc, x0, y0, z - 0.022f, 0.01f, 0.01f), i * Mathf.PI * 2f / 12f, i % 2 == 0));
        var beatRing = s.Quad("Beat", Ring(0.01f), x0, y0, z - 0.04f, 0.1f, 0.1f);
        var shock = s.Quad("Shock", Ring(0.006f), x0, y0, z - 0.045f, 0.1f, 0.1f);
        var flash = s.Quad("Flash", soft, x0, y0, z - 0.05f, 0.1f, 0.1f);
        var inflow = new List<Mote>();
        for (var i = 0; i < InCount; i++)
            inflow.Add(new Mote
            {
                Sr = s.Quad("In", disc, x0, y0, z - 0.025f, 0.01f, 0.01f),
                A = s.R() * Mathf.PI * 2f, R = s.H * (0.45f + 0.35f * s.R()), Spin = 2.2f + s.R() * 1.5f,
                Delay = 0.15f + s.R() * 0.6f, Speed = 0.5f + 0.3f * s.R(), Size = 0.008f + 0.008f * s.R(), Green = i % 3 == 0,
            });
        var burst = new List<Mote>();
        for (var i = 0; i < OutCount; i++)
            burst.Add(new Mote
            {
                Sr = s.Quad("Out", disc, x0, y0, s.RoleZ - 0.05f, 0.01f, 0.01f),
                A = s.R() * Mathf.PI * 2f, Speed = s.H * (0.35f + 0.55f * s.R()), Size = 0.008f + 0.012f * s.R(),
                Phase = s.R() * 10f, Green = i % 2 == 0, Spin = (s.R() - 0.5f) * 1.2f,
            });
        var beats = 0;
        var born = false;

        return t =>
        {
            bg.color = bgColor;
            // 心臓の鼓動
            while (beats < BeatAt.Length && t >= BeatAt[beats]) { beats++; Clink(0.18f); }
            if (!born && t >= BirthAt) { born = true; Clink(0.35f); KillSound(0.3f); }
            var lastBeat = beats > 0 ? BeatAt[beats - 1] : -9f;
            var beat = beats > 0 ? Mathf.Exp(-(t - lastBeat) * 7f) : 0f;
            var birth = born ? Mathf.Exp(-(t - BirthAt) * 3.5f) : 0f;
            var grow = Mathf.Clamp01(t / BirthAt);
            // 種: だんだん大きく、鼓動でふくらむ。誕生の後は静かに息をする
            var seedSize = s.H * (born ? 0.16f + 0.015f * Mathf.Sin(t * 3f) : 0.03f + 0.09f * Ease(grow)) * (1f + 0.5f * beat);
            Size(seed, seedSize * 2.2f, seedSize * 2.2f);
            Tint(seed, main, Mathf.Clamp01(0.35f + 0.4f * grow + 0.4f * beat));
            Size(seedCore, seedSize * 0.45f, seedSize * 0.45f);
            Tint(seedCore, core, Mathf.Clamp01(0.5f + 0.5f * grow));
            Tint(aura, main, 0.08f + 0.14f * grow + 0.2f * beat + 0.35f * birth);
            // 輪: 逆向きにゆっくり回りながら現れる
            var ringIn = Mathf.Clamp01(t / 0.5f);
            ringA.transform.localRotation = Quaternion.Euler(0f, 0f, t * 25f);
            ringB.transform.localRotation = Quaternion.Euler(0f, 0f, -t * 15f);
            Tint(ringA, main, 0.45f * ringIn * (1f - 0.5f * birth));
            Tint(ringB, life, 0.25f * ringIn * (1f - 0.5f * birth));
            foreach (var (sr, a, outer) in ticks)
            {
                var rr = s.H * (outer ? 0.36f : 0.275f) * 0.98f;
                var ang = a + (outer ? -t * 15f : t * 25f) * Mathf.Deg2Rad;
                Move(sr, x0 + Mathf.Cos(ang) * rr, y0 + Mathf.Sin(ang) * rr);
                var sz = s.H * (outer ? 0.012f : 0.009f);
                Size(sr, sz, sz);
                Tint(sr, outer ? life : main, 0.8f * ringIn);
            }
            // 鼓動の波紋
            var bk = beats > 0 ? Mathf.Clamp01((t - lastBeat) / 0.45f) : 1f;
            var br = s.H * (0.12f + 0.5f * Ease(bk));
            Size(beatRing, br, br);
            Tint(beatRing, main, beats > 0 && !born ? 0.7f * (1f - bk) : 0f);
            // 吸い込まれる光の粒 (うずを巻いて種へ)
            foreach (var m in inflow)
            {
                var k = (t - m.Delay) / m.Speed;
                if (k < 0f || k > 1f || born) { m.Sr.color = Color.clear; continue; }
                var r = m.R * (1f - Ease(k));
                var a = m.A + m.Spin * k;
                Move(m.Sr, x0 + Mathf.Cos(a) * r, y0 + Mathf.Sin(a) * r);
                var sz = s.H * m.Size;
                Size(m.Sr, sz, sz);
                Tint(m.Sr, m.Green ? life : core, Mathf.Clamp01(k * 4f) * 0.9f);
            }
            // 誕生: 光・衝撃の輪・はじける命の粒
            var fk = born ? Mathf.Clamp01((t - BirthAt) / 0.6f) : 0f;
            var fs = s.H * (0.2f + 1.1f * Ease(fk));
            Size(flash, fs, fs);
            Tint(flash, core, born ? 0.85f * (1f - fk) : 0f);
            var sk = born ? Mathf.Clamp01((t - BirthAt) / 0.7f) : 0f;
            var ss = s.H * (0.15f + 1.4f * Ease(sk));
            Size(shock, ss, ss);
            Tint(shock, life, born ? 0.8f * (1f - sk) : 0f);
            s.Shake(t, born ? 0.4f * (1f - Mathf.Clamp01((t - BirthAt) / 0.25f)) : 0.08f * beat);
            foreach (var m in burst)
            {
                if (!born) { m.Sr.color = Color.clear; continue; }
                var d = t - BirthAt;
                var travel = m.Speed * (1f - Mathf.Exp(-d * 2.2f)) / 2.2f * 2.2f; // すぐ広がって、だんだんゆっくり
                var a = m.A + m.Spin * d;
                var px = x0 + Mathf.Cos(a) * travel * 1.25f + Mathf.Sin(d * 1.7f + m.Phase) * s.H * 0.01f;
                var py = y0 + Mathf.Sin(a) * travel + d * s.H * 0.05f; // ゆっくり舞い上がる
                Move(m.Sr, px, py);
                var tw = 0.55f + 0.45f * Mathf.Sin(t * 9f + m.Phase * 3f);
                var sz = s.H * m.Size * (0.7f + 0.3f * tw);
                Size(m.Sr, sz, sz);
                Tint(m.Sr, m.Green ? life : main, Mathf.Clamp01(1.2f - d * 0.35f) * tw);
            }
        };
    }
}
