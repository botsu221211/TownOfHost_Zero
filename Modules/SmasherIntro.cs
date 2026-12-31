using System;
using System.Collections.Generic;
using UnityEngine;
using Mathf = TownOfHostZero.Modules.FastMath; // Unity の Mathf は遅いので (FastMath)

using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Modules.IntroKit;
using static TownOfHostZero.Modules.IntroStage;

namespace TownOfHostZero.Modules;

/// <summary>
/// スマッシャーを引いたホストの役職の発表の演出 (TOH_Zero)。「2 発で叩き割る」:
///   0.0 秒  画面いっぱいの黒いガラス。光の筋がゆっくり横切る
///   0.3 秒  1 発目 (キル): 役職名の左上にひびが小さく走る
///   0.8 秒  2 発目 (スマッシュ): 役職名の右下に大きなひびが走り、画面がびりびり揺れる
///   1.05 秒 ガラスが粉々に割れて飛び散り、奥の赤い光が見える。役職名がドンと大きく出て戻り、火の粉が上っていく
/// まれに (10 回に 1 回): 奥の光とガラスのかけらが金色
/// </summary>
public static class SmasherIntro
{
    private const float Hit1At = 0.3f, Hit2At = 0.8f, ShatterAt = 1.05f, CrackGrow = 0.12f;
    private const int Cols = 10, Rows = 6, EmberCount = 24;

    public static void TryPlay(IntroCutscene intro) => Play(intro, r => r == CustomRoles.Smasher, nameof(SmasherIntro), Build);

    private sealed class Shard
    {
        public SpriteRenderer Sr;
        public Vector2 Pos, Vel;
        public float Rot, Spin;
        public Color Color;
    }
    private sealed class Crack
    {
        public SpriteRenderer Sr;
        public Vector2 From, Dir;
        public float Len, At;
    }
    private sealed class Ember
    {
        public SpriteRenderer Sr;
        public float X, Phase, Speed, Size;
    }

    private static Action<float> Build(IntroStage s)
    {
        var x0 = s.Role.x;
        var y0 = s.Role.y;
        var z = s.BgZ;
        var gold = s.R() < 0.1f;
        var glowColor = gold ? new Color(1f, 0.75f, 0.25f) : new Color(1f, 0.12f, 0.18f);

        // 奥 (割れた後に見える): 暗い赤と、役職名の後ろの光・火の粉
        s.Backdrop(gold ? new Color(0.12f, 0.07f, 0.01f, 1f) : new Color(0.1f, 0f, 0.02f, 1f));
        var glow = s.Quad("Glow", Soft(), x0, y0, z - 0.01f, s.H * 1.4f, s.H * 1.4f);
        var dot = Disc();
        var embers = new List<Ember>();
        for (var i = 0; i < EmberCount; i++)
            embers.Add(new Ember
            {
                Sr = s.Quad("Ember", dot, x0, y0, z - 0.015f, 0.05f, 0.05f),
                X = s.C.x + (s.R() - 0.5f) * s.W, Phase = s.R(), Speed = 0.25f + 0.3f * s.R(), Size = 0.03f + 0.05f * s.R(),
            });

        // 手前のガラス: マスを斜めに 2 つに分けた三角のかけら
        var lower = Tex(64, 64, (x, y) => x + y < 0f ? 1f : 0f);
        var upper = Tex(64, 64, (x, y) => x + y >= 0f ? 1f : 0f);
        var cw = s.W / Cols;
        var ch = s.H / Rows;
        var shards = new List<Shard>();
        for (var c = 0; c < Cols; c++)
            for (var r = 0; r < Rows; r++)
                for (var k = 0; k < 2; k++)
                {
                    var p = new Vector2(s.C.x - s.W / 2f + cw * (c + 0.5f), s.C.y - s.H / 2f + ch * (r + 0.5f));
                    var v = 0.08f + 0.04f * s.R();
                    shards.Add(new Shard
                    {
                        Sr = s.Quad("Shard", k == 0 ? lower : upper, p.x, p.y, z - 0.02f, cw * 1.01f, ch * 1.01f),
                        Pos = p,
                        Color = gold ? new Color(v * 2.2f, v * 1.6f, v * 0.6f) : new Color(v, v * 0.9f, v * 1.15f),
                    });
                }
        var sheen = s.Quad("Sheen", Soft(), s.C.x, s.C.y, z - 0.025f, s.H * 0.5f, s.H * 1.6f);
        sheen.transform.localRotation = Quaternion.Euler(0f, 0f, -25f);

        // ひび (1 発目は小さく、2 発目は大きく)。役職名より手前
        var hit1 = new Vector2(x0 - s.HalfW * 0.85f, y0 + s.HalfH * 0.7f);
        var hit2 = new Vector2(x0 + s.HalfW * 0.55f, y0 - s.HalfH * 0.5f);
        var cracks = new List<Crack>();
        void Star(Vector2 at, int count, float minLen, float maxLen, float time)
        {
            for (var i = 0; i < count; i++)
            {
                var a = (i + 0.6f * s.R()) / count * Mathf.PI * 2f;
                var len = s.H * (minLen + (maxLen - minLen) * s.R());
                var sr = s.Quad("Crack", Jagged(s.Rng.Next(), 24, 256, 1.3f, 3f, 0.3f), at.x, at.y, s.RoleZ - 0.05f, len * 0.07f, len);
                sr.transform.localRotation = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg - 90f);
                cracks.Add(new Crack { Sr = sr, From = at, Dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a)), Len = len, At = time + 0.03f * s.R() });
            }
        }
        Star(hit1, 6, 0.08f, 0.22f, Hit1At);
        Star(hit2, 10, 0.2f, 0.75f, Hit2At);
        var ring1 = s.Quad("Ring1", Ring(0.03f), hit1.x, hit1.y, s.RoleZ - 0.06f, 1f, 1f);
        var ring2 = s.Quad("Ring2", Ring(0.03f), hit2.x, hit2.y, s.RoleZ - 0.06f, 1f, 1f);
        var flash = s.Quad("Flash", Solid(), s.C.x, s.C.y, s.RoleZ - 0.5f, s.W, s.H);
        var punch = s.CloneRole("Punch", Color.white);
        var ghost = s.CloneRole("Ghost", glowColor);
        var punchScale = punch.transform.localScale;
        var ghostPos = ghost.transform.localPosition;

        bool sound1 = false, sound2 = false, shattered = false;
        var last = 0f;

        return t =>
        {
            var dt = Mathf.Clamp(t - last, 0f, 0.05f);
            last = t;
            var since = t - ShatterAt;

            // 1 発目・2 発目の音
            if (!sound1 && t >= Hit1At) { sound1 = true; KillSound(0.45f); }
            if (!sound2 && t >= Hit2At) { sound2 = true; KillSound(0.7f); Clink(0.35f); }
            // 割れる: かけらに勢いをつける (2 発目のところから外へ。近いほど速い)
            if (!shattered && since >= 0f)
            {
                shattered = true;
                Clink(0.5f);
                KillSound(0.9f);
                foreach (var sh in shards)
                {
                    var away = sh.Pos - hit2;
                    var d = Mathf.Max(away.magnitude, 0.01f);
                    var speed = (2.5f + 3f * s.R()) * (1f + 2f * Mathf.Exp(-d / s.H * 3f));
                    sh.Vel = away / d * speed + new Vector2(0f, 1.5f * s.R());
                    sh.Spin = (s.R() - 0.5f) * 900f;
                }
            }

            // ガラス
            foreach (var sh in shards)
            {
                if (shattered)
                {
                    sh.Vel.y -= 9f * dt;
                    sh.Pos += sh.Vel * dt;
                    sh.Rot += sh.Spin * dt;
                    Move(sh.Sr, sh.Pos.x, sh.Pos.y);
                    sh.Sr.transform.localRotation = Quaternion.Euler(0f, 0f, sh.Rot);
                }
                // 割れた後は少し明るくなりながら消える
                var fade = shattered ? 1f - Mathf.Clamp01(since / 0.9f) : 1f;
                var lit = shattered ? 1f + 1.5f * (1f - fade) : 1f;
                sh.Sr.color = new Color(sh.Color.r * lit, sh.Color.g * lit, sh.Color.b * lit, fade);
            }
            // 光の筋がゆっくり横切る
            Move(sheen, s.C.x - s.W * 0.6f + s.W * 1.2f * Mathf.Repeat(t / 2.2f, 1f), s.C.y);
            Tint(sheen, Color.white, shattered ? 0f : 0.07f);

            // ひび: 打った所から伸びる。割れたらすぐ消える
            foreach (var cr in cracks)
            {
                var k = Ease((t - cr.At) / CrackGrow);
                var len = Mathf.Max(0.001f, cr.Len * k);
                var mid = cr.From + cr.Dir * (len / 2f);
                Move(cr.Sr, mid.x, mid.y);
                cr.Sr.transform.localScale = new Vector3(cr.Len * 0.07f, len * 24f / 256f, 1f);
                var a = t < cr.At ? 0f : shattered ? 1f - Mathf.Clamp01(since / 0.12f) : 0.95f;
                Tint(cr.Sr, new Color(1f, 0.95f, 0.95f), a);
            }
            // 打った所の輪
            void Ripple(SpriteRenderer sr, float at, float size)
            {
                var k = Mathf.Clamp01((t - at) / 0.35f);
                var d = s.H * size * Ease(k);
                sr.transform.localScale = new Vector3(d, d, 1f);
                Tint(sr, Color.white, t < at ? 0f : 0.8f * (1f - k));
            }
            Ripple(ring1, Hit1At, 0.25f);
            Ripple(ring2, Hit2At, 0.5f);

            // 光・揺れ
            float Pulse(float at, float len) => t < at ? 0f : 1f - Mathf.Clamp01((t - at) / len);
            flash.color = new Color(1f, 0.9f, 0.9f, Mathf.Max(0.25f * Pulse(Hit1At, 0.12f), Mathf.Max(0.4f * Pulse(Hit2At, 0.15f), 0.7f * Pulse(ShatterAt, 0.3f))));
            s.Shake(t, Mathf.Max(0.35f * Pulse(Hit1At, 0.15f), Mathf.Max(0.8f * Pulse(Hit2At, 0.25f), 1.4f * Pulse(ShatterAt, 0.45f))));

            // 奥の光・火の粉 (割れてから)
            var open = shattered ? Ease(since / 0.4f) : 0f;
            Tint(glow, glowColor, open * (0.55f + 0.1f * Mathf.Sin(t * 3f)));
            foreach (var e in embers)
            {
                var k = Mathf.Repeat(e.Phase + t * e.Speed, 1f);
                Move(e.Sr, e.X + Mathf.Sin(t * 2f + e.Phase * 9f) * 0.15f, s.C.y - s.H / 2f + s.H * k);
                Size(e.Sr, e.Size, e.Size);
                Tint(e.Sr, glowColor, open * 0.8f * Mathf.Sin(k * Mathf.PI));
            }

            // 役職名がドンと大きく出て戻る・色の残像が左右にぶれて重なる
            var pk = Pulse(ShatterAt, 0.35f);
            punch.transform.localScale = punchScale * (1f + 0.45f * pk * pk);
            punch.alpha = 0.85f * pk;
            var gk = Pulse(ShatterAt, 0.6f);
            ghost.transform.localPosition = ghostPos + new Vector3(0.15f * gk * Mathf.Sin(t * 70f), 0f, 0f);
            ghost.alpha = 0.6f * gk;
        };
    }
}
