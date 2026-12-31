using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Mathf = TownOfHostZero.Modules.FastMath; // Unity の Mathf は遅いので (FastMath)
using V2 = System.Numerics.Vector2;

using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Modules.IntroKit;
using static TownOfHostZero.Modules.IntroStage;

namespace TownOfHostZero.Modules;

/// <summary>
/// リフトキラーを引いたホストの役職の発表の演出 (TOH_Zero)。「画面外からこんにちは」:
///   0.0 秒  真っ暗な闇
///   0.2 秒  役職名を通る縦のひびが、上下へ走る (白い芯に紫の光)
///   0.75 秒 ひびが左右に裂けて開き、奥に紫の空間が見える。星が奥から飛んでくる。裂け目の縁が紫に光る
///           役職名は赤と水色にずれて揺れ (空間のゆがみ)、1 つに重なっていく
/// まれに (10 回に 1 回): 裂け目の右の縁から、小さな「こんにちは」が顔を出す
/// </summary>
public static class RiftKillerIntro
{
    private const float CrackAt = 0.2f, CrackGrow = 0.45f, OpenAt = 0.75f, OpenTime = 0.5f, GlitchEnd = 1.35f, HelloAt = 1.7f;
    private const int StarCount = 26;
    private static readonly Color Violet = new(0.7f, 0.35f, 1f);

    public static void TryPlay(IntroCutscene intro) => Play(intro, r => r == CustomRoles.RiftKiller, nameof(RiftKillerIntro), Build);

    private sealed class Star
    {
        public SpriteRenderer Sr;
        public Vector2 Dir;
        public float Phase, Speed;
    }

    private static Action<float> Build(IntroStage s)
    {
        var x0 = s.Role.x;
        var y0 = s.Role.y;
        var z = s.BgZ;
        // 奥の空間 (紫から藍の丸いグラデーション) と星
        var space = s.Quad("Space", Tex(64, 64, (x, y) => 1f), x0, y0, z, s.W, s.H);
        var nebula = s.Quad("Nebula", Soft(), x0, y0, z - 0.005f, s.H * 1.3f, s.H * 1.3f);
        var stars = new List<Star>();
        var dot = Disc();
        for (var i = 0; i < StarCount; i++)
        {
            var a = s.R() * Mathf.PI * 2f;
            stars.Add(new Star
            {
                Sr = s.Quad("Star", dot, x0, y0, z - 0.01f, 0.05f, 0.05f),
                Dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a)),
                Phase = s.R(), Speed = 0.35f + 0.4f * s.R(),
            });
        }
        // 手前の闇 (左右 2 枚。開くと左右へ動く)
        var left = s.Quad("DarkL", Solid(), x0 - s.W / 2f, s.C.y, z - 0.02f, s.W, s.H);
        var right = s.Quad("DarkR", Solid(), x0 + s.W / 2f, s.C.y, z - 0.02f, s.W, s.H);
        left.color = right.color = new Color(0.02f, 0.01f, 0.03f, 1f);
        // 裂け目の縁の光・ひび
        var edgeTex = Jagged(s.Rng.Next(), 32, 512, 1.6f, 4f, 0.2f);
        var edgeL = s.Quad("EdgeL", edgeTex, x0, s.C.y, z - 0.03f, s.H * 0.06f, s.H);
        var edgeR = s.Quad("EdgeR", edgeTex, x0, s.C.y, z - 0.03f, s.H * 0.06f, s.H);
        edgeR.flipX = true;
        var crack = s.Quad("Crack", Jagged(s.Rng.Next(), 48, 512, 1.8f, 6f, 0.25f), x0, y0, z - 0.04f, s.H * 0.09f, s.H);
        var flash = s.Quad("Flash", Solid(), s.C.x, s.C.y, s.RoleZ - 0.5f, s.W, s.H);
        // 役職名の色ずれ (赤・水色)
        var red = s.CloneRole("GlitchRed", new Color(1f, 0.25f, 0.4f));
        var cyan = s.CloneRole("GlitchCyan", new Color(0.25f, 0.9f, 1f));
        var basePos = red.transform.localPosition;
        // まれ: こんにちは
        TextMeshPro hello = null;
        if (s.R() < 0.1f)
        {
            var src = s.Intro.RoleBlurbText != null ? s.Intro.RoleBlurbText : s.Intro.RoleText;
            hello = IntroParts.CloneText(src, s.Root, "Hello", s.Layer);
            hello.text = "こんにちは";
            hello.fontSize = src.fontSize * 0.7f;
            hello.color = new Color(0.9f, 0.8f, 1f, 0f);
        }
        var opened = false;
        var gapMax = Mathf.Max(s.HalfW * 2.6f, s.H * 0.35f);

        return t =>
        {
            // 奥の空間
            space.color = new Color(0.07f, 0.02f, 0.14f, 1f);
            Tint(nebula, Violet, 0.35f + 0.05f * Mathf.Sin(t * 2f));
            nebula.transform.localRotation = Quaternion.Euler(0f, 0f, t * 8f);
            foreach (var st in stars)
            {
                // 奥 (真ん中) から外へ飛んでくる。外ほど大きく明るい
                var k = Mathf.Repeat(st.Phase + t * st.Speed, 1f);
                var dist = k * k * s.H * 0.8f;
                Move(st.Sr, x0 + st.Dir.x * dist, y0 + st.Dir.y * dist);
                var size = 0.02f + 0.07f * k;
                Size(st.Sr, size, size);
                Tint(st.Sr, new Color(0.9f, 0.85f, 1f), Mathf.Clamp01(k * 2f));
            }
            // ひびが走る
            var g = Ease((t - CrackAt) / CrackGrow);
            Size(crack, s.H * 0.09f, Mathf.Max(0.001f, s.H * g));
            var o = Ease((t - OpenAt) / OpenTime);
            Tint(crack, new Color(0.95f, 0.88f, 1f), t < CrackAt ? 0f : (1f - o) * (0.85f + 0.15f * Mathf.Sin(t * 60f)));
            // 開く
            if (!opened && t >= OpenAt)
            {
                opened = true;
                KillSound(0.6f);
                Clink(0.35f);
            }
            var gap = gapMax * o;
            Move(left, x0 - gap / 2f - s.W / 2f, s.C.y);
            Move(right, x0 + gap / 2f + s.W / 2f, s.C.y);
            Move(edgeL, x0 - gap / 2f, s.C.y);
            Move(edgeR, x0 + gap / 2f, s.C.y);
            var edgeA = o <= 0f ? 0f : 0.75f + 0.25f * Mathf.Sin(t * 9f);
            Tint(edgeL, Violet, edgeA);
            Tint(edgeR, Violet, edgeA);
            var since = t - OpenAt;
            flash.color = new Color(0.85f, 0.7f, 1f, since >= 0f ? 0.5f * (1f - Mathf.Clamp01(since / 0.3f)) : 0f);
            s.Shake(t, since >= 0f ? 1f - Mathf.Clamp01(since / 0.35f) : 0f);
            // 色ずれ: 開いた時が一番大きく、だんだん重なる。始めのうちは横に小刻みに飛ぶ
            var gk = since < 0f ? 0f : 1f - Mathf.Clamp01(since / (GlitchEnd - OpenAt));
            var jitter = gk > 0.4f && s.R() < 0.3f ? (s.R() - 0.5f) * 0.4f : 0f;
            red.transform.localPosition = basePos + new Vector3(-0.12f * gk + jitter, 0.02f * gk, 0f);
            cyan.transform.localPosition = basePos + new Vector3(0.12f * gk - jitter, -0.02f * gk, 0f);
            red.alpha = cyan.alpha = 0.75f * gk;
            // まれ: 右の縁から顔を出して、小さく揺れる
            if (hello != null)
            {
                var hk = Spring((t - HelloAt) / 0.6f);
                var hx = x0 + gap / 2f - 0.05f - 0.55f * hk;
                IntroParts.PlaceAt(hello, s.Tf, hx, y0 - s.HalfH - s.H * 0.16f, s.RoleZ - 0.1f);
                hello.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 6f) * 8f * Mathf.Clamp01(hk));
                hello.alpha = t < HelloAt ? 0f : 1f;
            }
        };
    }
}
