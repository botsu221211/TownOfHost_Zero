using System;
using System.Collections.Generic;
using UnityEngine;
using Mathf = TownOfHostZero.Modules.FastMath; // Unity の Mathf は遅いので (FastMath)

using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Modules.IntroKit;
using static TownOfHostZero.Modules.IntroStage;

namespace TownOfHostZero.Modules;

/// <summary>
/// フライドポテト・マッドフライドポテトを引いたホストの役職の発表の演出 (TOH_Zero)。揚げたて:
///   0.0 秒  深い赤の地に、役職名の後ろから暖かい光
///   0.55 秒 役職名の後ろからポテトがはじけ飛ぶ (光の輪と小さな揺れ)。ポテトは回りながら弧を描いて落ちていく
///   0.8 秒  塩がきらきら舞い落ちる
/// 役職名の下には自分の姿が出るので、ポテトは上と左右へ飛ばす
/// マッドフライドポテトは、地が黒紫・光が赤・ポテトが焦げた赤
/// まれに (10 回に 1 回): はじけるのが 2 回
/// </summary>
public static class FriedPotatoIntro
{
    private const float BurstAt = 0.55f, SecondBurstAt = 1.25f, SaltAt = 0.8f;
    private const int FryCount = 22, SaltCount = 18;

    public static void TryPlay(IntroCutscene intro) =>
        Play(intro, r => r is CustomRoles.FriedPotato or CustomRoles.MadFriedPotato, nameof(FriedPotatoIntro), Build);

    private sealed class Fry
    {
        public SpriteRenderer Sr;
        public float Vx, Vy, Spin, Rot0, Delay, Len;
    }

    /// <summary>ポテト 1 本: 真ん中が明るく、ふちと両端が少し焦げた色。両端は丸い</summary>
    private static Texture2D FryTexture() => IntroParts.Raw(16, 112, (x, y) =>
    {
        var u = (x + 0.5f) / 16f * 2f - 1f;   // -1 〜 1 (幅)
        var v = (y + 0.5f) / 112f * 2f - 1f;  // -1 〜 1 (長さ)
        var end = Mathf.Abs(v);
        // 角の丸い四角の形
        var ex = Mathf.Max(0f, end - 0.86f) / 0.14f;
        var shape = Mathf.Clamp01((1f - Mathf.Sqrt(u * u + ex * ex)) * 8f);
        var light = 1f - u * u * 0.55f;                                // 真ん中が明るい
        light += Mathf.Clamp01(0.35f - Mathf.Abs(u + 0.35f)) * 0.5f;   // 左寄りのつや
        var burnt = Mathf.Clamp01((end - 0.7f) / 0.3f) * 0.35f;        // 両端の焦げ
        var r = Mathf.Clamp01((1f - burnt * 0.3f) * light);
        var g = Mathf.Clamp01((0.8f - burnt) * light);
        var b = Mathf.Clamp01((0.32f - burnt * 0.6f) * light);
        return (r, g, b, shape);
    });

    private static Action<float> Build(IntroStage s)
    {
        var mad = PlayerControl.LocalPlayer.GetCustomRole() == CustomRoles.MadFriedPotato;
        var x0 = s.Role.x;
        var y0 = s.Role.y;
        var z = s.BgZ;
        var bgColor = mad ? new Color(0.09f, 0.02f, 0.07f) : new Color(0.36f, 0.04f, 0.03f);
        var lightColor = mad ? new Color(1f, 0.15f, 0.2f) : new Color(1f, 0.72f, 0.28f);
        var fryTint = mad ? new Color(1f, 0.55f, 0.45f) : Color.white;
        var bg = s.Backdrop(bgColor);
        var soft = Soft();
        var light = s.Quad("Light", soft, x0, y0, z - 0.01f, s.H * 1.3f, s.H * 1.3f);
        var ring = s.Quad("Ring", Ring(0.012f), x0, y0, z - 0.02f, 0.1f, 0.1f);
        // ポテト: 上と左右へ (真下には飛ばさない)
        var fryTex = FryTexture();
        var fries = new List<Fry>();
        var twice = s.R() < 0.1f;
        for (var i = 0; i < FryCount; i++)
        {
            var second = twice && i % 2 == 1;
            var a = Mathf.Deg2Rad * (-25f + 230f * ((i + s.R() * 0.8f) / FryCount)); // -25° 〜 205° (右下〜上〜左下)
            var speed = s.H * (0.75f + 0.45f * s.R());
            var len = s.H * (0.1f + 0.05f * s.R());
            fries.Add(new Fry
            {
                Sr = s.Quad("Fry", fryTex, x0, y0, z - 0.03f - i * 0.0005f, len * 16f / 112f, len),
                Vx = Mathf.Cos(a) * speed * 1.25f, Vy = Mathf.Sin(a) * speed, Len = len,
                Spin = (s.R() - 0.5f) * 720f, Rot0 = s.R() * 360f,
                Delay = (second ? SecondBurstAt : BurstAt) + s.R() * 0.06f,
            });
        }
        var salts = new List<(SpriteRenderer sr, float x, float phase, float speed)>();
        var disc = Disc();
        for (var i = 0; i < SaltCount; i++)
            salts.Add((s.Quad("Salt", disc, x0, y0, s.RoleZ - 0.05f, 0.03f, 0.03f), s.C.x + (s.R() - 0.5f) * s.W * 0.8f, s.R(), 0.25f + 0.2f * s.R()));
        var bursts = 0;
        var gravity = s.H * 1.6f;

        return t =>
        {
            bg.color = bgColor;
            Tint(light, lightColor, 0.3f + 0.06f * Mathf.Sin(t * 3f) + (t >= BurstAt ? 0.25f * Mathf.Exp(-(t - BurstAt) * 4f) : 0f));
            // はじける: 音・光の輪・小さな揺れ
            var want = t >= SecondBurstAt && twice ? 2 : t >= BurstAt ? 1 : 0;
            if (want > bursts) { bursts = want; Clink(0.3f); KillSound(0.25f); }
            var last = bursts == 2 ? SecondBurstAt : BurstAt;
            var rk = bursts == 0 ? 0f : Mathf.Clamp01((t - last) / 0.45f);
            var rs = s.HalfW * 2f + s.H * 0.5f * Ease(rk);
            Size(ring, rs, rs);
            Tint(ring, lightColor, bursts == 0 ? 0f : 0.7f * (1f - rk));
            s.Shake(t, bursts == 0 ? 0f : 0.35f * (1f - Mathf.Clamp01((t - last) / 0.2f)));
            // ポテト: 飛び出して、回りながら弧を描いて落ちる
            foreach (var f in fries)
            {
                var k = t - f.Delay;
                if (k < 0f) { f.Sr.color = Color.clear; continue; }
                Move(f.Sr, x0 + f.Vx * k, y0 + f.Vy * k - gravity * k * k * 0.5f);
                f.Sr.transform.localRotation = Quaternion.Euler(0f, 0f, f.Rot0 + f.Spin * k);
                var pop = Mathf.Min(1f, k / 0.08f); // 出てすぐは少し小さい
                Size(f.Sr, f.Len * 16f / 112f * pop, f.Len * pop);
                Tint(f.Sr, fryTint, 1f);
            }
            // 塩: ゆっくり舞い落ちながらきらめく
            foreach (var (sr, sx, phase, speed) in salts)
            {
                var k = Mathf.Repeat(phase + (t - SaltAt) * speed, 1f);
                Move(sr, sx + Mathf.Sin(t * 2f + phase * 9f) * s.W * 0.01f, s.C.y + s.H * 0.5f - k * s.H);
                var tw = 0.5f + 0.5f * Mathf.Sin(t * 18f + phase * 30f);
                var size = s.H * (0.006f + 0.006f * tw);
                Size(sr, size, size);
                Tint(sr, Color.white, t < SaltAt ? 0f : 0.85f * tw * Mathf.Clamp01((t - SaltAt) / 0.3f));
            }
        };
    }
}
