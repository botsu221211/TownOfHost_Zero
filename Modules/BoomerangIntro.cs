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
/// ブーメラン使いを引いたホストの役職の発表の演出 (TOH_Zero)。「投げたものは、必ず手元に戻ってくる」を絵にする:
///   0.0 秒  夕暮れの暗い空。役職名の左の手元にブーメラン。少し後ろへ引いて構える
///   0.3 秒  投げる: 役職名を横に切り裂いて飛ぶ。当たった文字はくるくる回りながら宙に弾け飛ぶ
///   0.75 秒 右の端で大きく宙返りして (ゆっくり見える)、戻ってくる
///   1.05 秒 戻る道で、弾け飛んだ文字を 1 文字ずつ元の場所へ「カカカッ」とはめ直していく
///   1.5 秒  手元でパシッと受け止める (勢いで少し後ろへ押され、手の中でまだ回ってから止まる)。風の筋が後ろへ抜け、
///           できあがった役職名の上を光が右へ走る
/// まれに (10 回に 1 回): 残像と光が金色
/// 役職名は 1 文字ずつ写した文字で動かす (本来の役職名は見えなくするだけ。失敗したら元に戻す)
/// </summary>
public static class BoomerangIntro
{
    private const float ThrowAt = 0.3f, OutTime = 0.45f, LoopTime = 0.3f, BackTime = 0.45f;
    private const float LoopAt = ThrowAt + OutTime, BackAt = LoopAt + LoopTime, CatchAt = BackAt + BackTime;
    private const float SnapTime = 0.12f, GleamAt = CatchAt + 0.1f, GleamTime = 0.4f;
    private const int TrailCount = 14, DustCount = 30, WindCount = 6;
    private const float TrailGap = 0.022f, Spin = 1500f;

    public static void TryPlay(IntroCutscene intro) => Play(intro, r => r == CustomRoles.Boomerang, nameof(BoomerangIntro), Build);

    private sealed class Dust
    {
        public SpriteRenderer Sr;
        public float Y, Phase, Speed, Size;
    }

    /// <summary>役職名の 1 文字。Holder が文字の真ん中 (回る中心)</summary>
    private sealed class Letter
    {
        public Transform Holder;
        public TextMeshPro Text;
        public Vector2 Home, Vel;
        public float Turn, HitAt, SnapAt;
        public bool Snapped;
    }

    private static Action<float> Build(IntroStage s)
    {
        var x0 = s.Role.x;
        var y0 = s.Role.y;
        var z = s.BgZ;
        var gold = s.R() < 0.1f;
        var trailColor = gold ? new Color(1f, 0.82f, 0.3f) : new Color(1f, 0.55f, 0.25f);
        var glowColor = gold ? new Color(1f, 0.8f, 0.3f) : new Color(1f, 0.35f, 0.15f);

        // 奥: 夕暮れの暗い空と、役職名の後ろの夕日のような光・風に流れるちり
        s.Backdrop(new Color(0.06f, 0.03f, 0.07f, 1f));
        var sun = s.Quad("Sun", Soft(), x0, y0 - s.H * 0.15f, z - 0.01f, s.H * 1.6f, s.H * 1.2f);
        var glow = s.Quad("Glow", Soft(), x0, y0, z - 0.012f, s.H * 0.9f, s.H * 0.9f);
        var dot = Disc();
        var dust = new List<Dust>();
        for (var i = 0; i < DustCount; i++)
            dust.Add(new Dust
            {
                Sr = s.Quad("Dust", dot, 0f, 0f, z - 0.015f, 0.04f, 0.04f),
                Y = s.C.y + (s.R() - 0.5f) * s.H, Phase = s.R(), Speed = 0.12f + 0.18f * s.R(), Size = 0.02f + 0.04f * s.R(),
            });

        // ブーメランと残像
        var tex = BoomerangTexture();
        var size = s.H * 0.2f;
        var trail = new List<SpriteRenderer>();
        for (var i = 0; i < TrailCount; i++)
            trail.Add(s.Quad("Trail", tex, x0, y0, s.RoleZ - 0.05f + i * 0.001f, size, size));
        var boom = s.Quad("Boomerang", tex, x0, y0, s.RoleZ - 0.07f, size, size);

        // 飛ぶ道: 手元 (左) → 役職名を横切って右の端 → 上へ宙返り → 同じ高さを左へ戻る
        var left = x0 - s.HalfW - size * 0.9f;
        var right = x0 + s.HalfW + size * 0.9f;
        var loopR = s.H * 0.12f;
        var hand = new Vector2(left, y0);
        float BackEase(float k) => 1f - (1f - k) * (1f - k); // 戻りは手元の前でゆっくり
        Vector2 Where(float t, out float rot)
        {
            rot = 35f - Mathf.Max(0f, Mathf.Min(t, CatchAt) - ThrowAt) * Spin; // 時計回りに速く回る
            if (t < ThrowAt)
            {
                // 構え: 少し後ろへ引いて、斜めに傾ける
                var k = Ease(t / ThrowAt);
                rot = 35f * k;
                return hand + new Vector2(-0.25f * k, -0.08f * k);
            }
            if (t < LoopAt)
            {
                var k = (t - ThrowAt) / OutTime;
                return new Vector2(Mathf.Lerp(left, right, k), y0 - 0.06f * Mathf.Sin(k * Mathf.PI));
            }
            if (t < BackAt)
            {
                // 宙返り: 真ん中でゆっくりになる (下 → 右 → 上 → 左 → 下)
                var k = (t - LoopAt) / LoopTime;
                var e = k * k * (3f - 2f * k);
                var a = -Mathf.PI / 2f + e * Mathf.PI * 2f;
                return new Vector2(right + Mathf.Cos(a) * loopR, y0 + loopR + Mathf.Sin(a) * loopR);
            }
            if (t < CatchAt)
            {
                var k = BackEase((t - BackAt) / BackTime);
                return new Vector2(Mathf.Lerp(right, left, k), y0 + 0.08f * Mathf.Sin(k * Mathf.PI));
            }
            // 受け止めた後: 勢いで少し後ろへ押されて戻る。手の中でまだ回って、だんだん止まる
            var since = t - CatchAt;
            rot -= Spin / 8f * (1f - Mathf.Exp(-since * 8f));
            rot += 10f * Mathf.Sin(since * 2.2f) * (1f - Mathf.Exp(-since * 3f));
            var push = since * 12f * Mathf.Exp(1f - since * 12f); // 1/12 秒で一番押される
            return hand + new Vector2(-0.3f * push, 0.05f * Mathf.Sin(since * 1.7f));
        }

        // 役職名を 1 文字ずつ写す (本来の役職名は見えなくする)
        var roleText = s.Intro.RoleText;
        var roleRenderer = roleText.GetComponent<MeshRenderer>();
        var roleColor = roleText.color;
        roleColor.a = 1f;
        var letters = new List<Letter>();
        var ti = roleText.textInfo;
        var rt = roleText.transform;
        for (var i = 0; i < ti.characterCount; i++)
        {
            var ci = ti.characterInfo[i];
            if (!ci.isVisible) continue;
            var center = s.Tf.InverseTransformPoint(rt.TransformPoint((ci.bottomLeft + ci.topRight) / 2f));
            var holder = new GameObject("Letter") { layer = s.Layer };
            holder.transform.SetParent(s.Root.transform, false);
            holder.transform.localPosition = new Vector3(center.x, center.y, s.RoleZ);
            var tmp = IntroParts.CloneText(roleText, holder, "Char", s.Layer);
            tmp.enableAutoSizing = false;
            tmp.text = ci.character.ToString();
            tmp.fontSize = roleText.fontSize;
            tmp.fontStyle = roleText.fontStyle;
            tmp.color = roleColor;
            IntroParts.PlaceAt(tmp, holder.transform, 0f, 0f, 0f);
            var n = letters.Count;
            var up = n % 2 == 0 ? 1f : -1f;
            // 当たる時と戻す時: ブーメランが文字の真上を通る時
            var outK = Mathf.Clamp01((center.x - left) / (right - left));
            var backK = 1f - Mathf.Sqrt(Mathf.Clamp01(1f - (right - center.x) / (right - left)));
            letters.Add(new Letter
            {
                Holder = holder.transform,
                Text = tmp,
                Home = new Vector2(center.x, center.y),
                Vel = new Vector2(s.H * (0.25f + 0.25f * s.R()), up * s.H * (0.35f + 0.35f * s.R())),
                Turn = (s.R() < 0.5f ? 1f : -1f) * (400f + 500f * s.R()),
                HitAt = ThrowAt + outK * OutTime,
                SnapAt = BackAt + backK * BackTime,
            });
        }
        var useLetters = letters.Count > 0;
        float Drift(float dt) => (1f - Mathf.Exp(-dt * 3f)) / 3f; // 弾け飛んで宙で止まる
        Vector2 Away(Letter l, float dt, out float turn)
        {
            var d = Drift(dt);
            turn = l.Turn * d;
            return l.Home + l.Vel * d + new Vector2(0f, 0.04f * Mathf.Sin(dt * 5f + l.Turn));
        }

        // 受け止めた時の風の筋 (手元から後ろへ)・役職名の上を走る光
        var winds = new List<SpriteRenderer>();
        var windTex = Tex(64, 8, (x, y) => (1f - Mathf.Abs(y) * 2f) * (0.5f - x));
        for (var i = 0; i < WindCount; i++)
            winds.Add(s.Quad("Wind", windTex, hand.x, hand.y + (i - (WindCount - 1) / 2f) * size * 0.22f, s.RoleZ - 0.06f, 1f, 0.05f));
        var gleam = s.Quad("Gleam", Soft(), left, y0, s.RoleZ + 0.005f, size * 0.7f, s.HalfH * 4f);

        bool thrown = false, caught = false;

        return t =>
        {
            if (!thrown && t >= ThrowAt) { thrown = true; Clink(0.3f); }
            if (!caught && t >= CatchAt) { caught = true; KillSound(0.8f); Clink(0.5f); }

            // ブーメラン
            var pos = Where(t, out var rot);
            var pop = t < CatchAt ? 1f : 1f + 0.15f * Mathf.Exp(-(t - CatchAt) * 8f);
            Move(boom, pos.x, pos.y);
            boom.transform.localScale = new Vector3(size * pop, size * pop, 1f);
            boom.transform.localRotation = Quaternion.Euler(0f, 0f, rot);
            boom.color = Color.white;

            // 残像: 少し前の位置に、だんだん薄く
            var flying = t >= ThrowAt && t < CatchAt + 0.15f;
            for (var i = 0; i < trail.Count; i++)
            {
                var tt = t - (i + 1) * TrailGap;
                var sr = trail[i];
                if (!flying || tt < ThrowAt) { Tint(sr, trailColor, 0f); continue; }
                var p = Where(Mathf.Min(tt, CatchAt - 0.001f), out var r);
                Move(sr, p.x, p.y);
                sr.transform.localRotation = Quaternion.Euler(0f, 0f, r);
                var fade = t < CatchAt ? 1f : 1f - Mathf.Clamp01((t - CatchAt) / 0.15f);
                Tint(sr, trailColor, 0.45f * (1f - (float)i / trail.Count) * fade);
            }

            // 文字: 当たると弾け飛び、戻ってきたブーメランが通るとはめ直される
            if (useLetters)
            {
                try
                {
                    if (roleRenderer != null) roleRenderer.enabled = false;
                    var gx = Mathf.Lerp(left, right, Ease((t - GleamAt) / GleamTime));
                    foreach (var l in letters)
                    {
                        Vector2 lp = l.Home;
                        float turn = 0f, scale = 1f;
                        var c = roleColor;
                        if (t >= l.HitAt && t < l.SnapAt)
                        {
                            lp = Away(l, t - l.HitAt, out turn);
                            scale = 0.85f;
                            // 切られた瞬間は明るく光る
                            c = Color.Lerp(roleColor, Color.white, 1f - Mathf.Clamp01((t - l.HitAt) / 0.2f));
                        }
                        else if (t >= l.SnapAt)
                        {
                            if (!l.Snapped) { l.Snapped = true; Clink(0.15f); }
                            var k = Mathf.Clamp01((t - l.SnapAt) / SnapTime);
                            var from = Away(l, l.SnapAt - l.HitAt, out var fromTurn);
                            var e = k * k;
                            lp = Vector2.Lerp(from, l.Home, e);
                            turn = Mathf.Lerp(fromTurn, 0f, e);
                            var after = t - l.SnapAt - SnapTime;
                            scale = after < 0f ? Mathf.Lerp(0.85f, 1.25f, e) : 1f + 0.25f * Mathf.Exp(-after * 14f);
                            c = Color.Lerp(roleColor, trailColor, after < 0f ? 1f : Mathf.Exp(-after * 8f));
                        }
                        // 光が通る所の文字は白く
                        var g = t < GleamAt ? 0f : Mathf.Clamp01(1f - Mathf.Abs(gx - l.Home.x) / (size * 0.5f)) * (1f - Mathf.Clamp01((t - GleamAt - GleamTime) / 0.2f));
                        c = Color.Lerp(c, Color.white, 0.8f * g);
                        l.Holder.localPosition = new Vector3(lp.x, lp.y, s.RoleZ);
                        l.Holder.localRotation = Quaternion.Euler(0f, 0f, turn);
                        l.Holder.localScale = new Vector3(scale, scale, 1f);
                        l.Text.color = c;
                    }
                    var gk = t < GleamAt ? 0f : Mathf.Sin(Mathf.Clamp01((t - GleamAt) / GleamTime) * Mathf.PI);
                    Move(gleam, gx, y0);
                    Tint(gleam, Color.white, 0.25f * gk);
                }
                catch
                {
                    // 写した文字が動かせない時は本来の役職名を出す
                    useLetters = false;
                    if (roleRenderer != null) roleRenderer.enabled = true;
                    foreach (var l in letters) if (l.Holder != null) l.Holder.gameObject.SetActive(false);
                    throw;
                }
            }

            // 風の筋: 受け止めた瞬間に手元から後ろへ伸びて消える
            var wk = t < CatchAt ? -1f : (t - CatchAt) / 0.35f;
            for (var i = 0; i < winds.Count; i++)
            {
                var w = winds[i];
                if (wk < 0f || wk > 1f) { Tint(w, trailColor, 0f); continue; }
                var len = size * (1.2f + 0.8f * ((i * 7) % 3)) * Ease(wk * 1.6f);
                Size(w, len, 0.05f);
                Move(w, hand.x - size * 0.4f - len / 2f - wk * size, w.transform.localPosition.y);
                Tint(w, trailColor, 0.7f * (1f - wk));
            }

            // 空・光・ちり
            Tint(sun, glowColor, 0.18f + 0.04f * Mathf.Sin(t * 1.3f));
            var settled = caught ? Ease((t - CatchAt) / 0.5f) : 0f;
            Tint(glow, glowColor, 0.2f + 0.35f * settled);
            foreach (var d in dust)
            {
                var k = Mathf.Repeat(d.Phase + t * d.Speed, 1f);
                Move(d.Sr, s.C.x - s.W / 2f + s.W * k, d.Y + Mathf.Sin(t * 1.5f + d.Phase * 7f) * 0.1f);
                Size(d.Sr, d.Size, d.Size);
                Tint(d.Sr, glowColor, 0.5f * Mathf.Sin(k * Mathf.PI));
            }
        };
    }

    /// <summary>
    /// ブーメランの絵: 2 本の腕が「へ」の字に開いた木のブーメラン。根元は丸く、先へ行くほど細い。
    /// 縁は濃い茶色、腕の真ん中に明るい線、先は赤く塗る。真ん中が回る中心
    /// </summary>
    private static Texture2D BoomerangTexture()
    {
        const int n = 256;
        var apex = new V2(0f, 0.13f);
        V2[] left = { apex, new(-0.2f, 0.03f), new(-0.41f, -0.19f) };
        V2[] right = { apex, new(0.2f, 0.03f), new(0.41f, -0.19f) };
        return IntroParts.Raw(n, n, (px, py) =>
        {
            var p = new V2((px + 0.5f) / n - 0.5f, (py + 0.5f) / n - 0.5f);
            Nearest(p, left, out var dl, out var sl);
            Nearest(p, right, out var dr, out var sr);
            var d = Mathf.Min(dl, dr);
            var along = dl < dr ? sl : sr; // 0 = 根元, 1 = 先
            var th = 0.085f - 0.03f * along;
            var a = Mathf.Clamp01((th - d) * 220f);
            if (a <= 0f) return (0f, 0f, 0f, 0f);
            var edge = d / th;
            float r, g, b;
            if (edge > 0.82f) { r = 0.24f; g = 0.11f; b = 0.05f; }               // 縁
            else if (along > 0.8f) { r = 0.86f; g = 0.2f; b = 0.14f; }           // 赤い先
            else if (edge < 0.3f && along > 0.1f) { r = 0.99f; g = 0.86f; b = 0.6f; } // 明るい線
            else
            {
                var shade = 1f - 0.3f * edge * edge;
                r = 0.76f * shade; g = 0.45f * shade; b = 0.2f * shade;          // 木
            }
            // 上側に少しつや
            if (p.Y > -0.1f && edge < 0.82f) { var k = 0.08f * (1f - edge); r += k; g += k; b += k; }
            return (r, g, b, a);
        });
    }

    /// <summary>折れ線 pts までの距離と、根元からの進み具合 (0〜1)</summary>
    private static void Nearest(V2 p, V2[] pts, out float dist, out float along)
    {
        dist = float.MaxValue;
        along = 0f;
        float total = 0f;
        for (var i = 0; i < pts.Length - 1; i++) total += V2.Distance(pts[i], pts[i + 1]);
        float walked = 0f;
        for (var i = 0; i < pts.Length - 1; i++)
        {
            var a = pts[i];
            var b = pts[i + 1];
            var ab = b - a;
            var len = ab.Length();
            var t = Mathf.Clamp01(V2.Dot(p - a, ab) / Mathf.Max(len * len, 0.0001f));
            var d = V2.Distance(p, a + ab * t);
            if (d < dist) { dist = d; along = (walked + len * t) / total; }
            walked += len;
        }
    }
}
