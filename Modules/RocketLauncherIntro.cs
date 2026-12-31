using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Mathf = TownOfHostZero.Modules.FastMath; // Unity の Mathf は遅いので (FastMath)

using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Modules.IntroKit;
using static TownOfHostZero.Modules.IntroStage;

namespace TownOfHostZero.Modules;

/// <summary>
/// ロケットランチャーを引いたホストの役職の発表の演出 (TOH_Zero)。「飛べ！命よ！！」:
///   0.0 秒  夕暮れの空。左下の発射台に白いミサイル。その上に、この試合のだれか (本物のクルーの絵・帽子つき) がまたがっている
///           ノズルがだんだん赤く光り、機体が小刻みに震え、足元から煙が漏れる
///   0.5 秒  点火: 炎が噴き出し、足元の煙が左右に大きく広がる。画面が揺れる
///   0.5 秒〜 ミサイルはだんだん速くなりながら、弧を描いて右上へ飛んでいく。後ろに太い飛行機雲が残る
///           役職名の所を通ると、役職名が熱でオレンジに光りながら出る
///   その後  ミサイルは画面の外へ。飛行機雲がゆっくり広がって薄れる
/// まれに (10 回に 1 回): ミサイルが金色
/// 役職名はミサイルが通るまで見えなくしておく (失敗したら元に戻す)
/// </summary>
public static class RocketLauncherIntro
{
    private const float IgniteAt = 0.5f, FlyTime = 0.85f;
    private const int StarCount = 30, TrailCount = 90, BillowCount = 16;
    private const float TrailGap = 0.01f, TrailLife = 2.2f;

    public static void TryPlay(IntroCutscene intro) => Play(intro, r => r == CustomRoles.RocketLauncher, nameof(RocketLauncherIntro), Build);

    private sealed class Puff { public SpriteRenderer Sr; public float At = -9f, Size; public Vector2 Pos, Drift; }

    private static Action<float> Build(IntroStage s)
    {
        var c = s.C;
        var z = s.BgZ;
        var gold = s.R() < 0.1f;

        // 奥: 夕暮れの空 (上は紺・下は橙)・上の方に少し星・下に黒い地面
        var sky = s.Quad("Sky", SkyTexture(), c.x, c.y, z, s.W, s.H);
        sky.color = Color.white;
        var dot = Disc();
        var stars = new List<(SpriteRenderer sr, float ph)>();
        for (var i = 0; i < StarCount; i++)
        {
            var sz = 0.015f + 0.03f * s.R();
            stars.Add((s.Quad("Star", dot, c.x + (s.R() - 0.5f) * s.W, c.y + s.H * (0.15f + 0.33f * s.R()), z - 0.01f, sz, sz), s.R() * 6.28f));
        }
        var ground = s.Quad("Ground", Solid(), c.x, c.y - s.H * 0.46f, z - 0.02f, s.W, s.H * 0.14f);
        ground.color = new Color(0.03f, 0.02f, 0.04f, 1f);

        // ミサイル・炎・またがる人を 1 つにまとめて回す
        var len = s.H * 0.36f;
        var pivot = new GameObject("Missile") { layer = s.Layer };
        pivot.transform.SetParent(s.Root.transform, false);
        SpriteRenderer Child(string name, Texture2D tex, float x, float y, float dz, float w, float h)
        {
            var sr = s.Quad(name, tex, 0f, 0f, 0f, w, h);
            sr.transform.SetParent(pivot.transform, false);
            sr.transform.localPosition = new Vector3(x, y, dz);
            return sr;
        }
        var flameLen = len * 0.7f;
        var flame = Child("Flame", FlameTexture(), -len * 0.5f - flameLen * 0.42f, 0f, 0.01f, flameLen, flameLen * 0.5f);
        var glow = Child("NozzleGlow", Soft(), -len * 0.46f, 0f, 0.005f, len * 0.3f, len * 0.3f);
        var missile = Child("Body", MissileTexture(gold), 0f, 0f, 0f, len, len * 0.5f);
        missile.color = Color.white;
        var rider = MakeRider(s, pivot, len);

        // 煙: 飛行機雲 (飛んだ後に残る) と、点火した時に足元で広がる煙
        var trail = new List<Puff>();
        for (var i = 0; i < TrailCount; i++) trail.Add(new Puff { Sr = s.Quad("Trail", Soft(), 0f, 0f, s.RoleZ - 0.01f - i * 0.0002f, 1f, 1f) });
        var nextTrail = 0;
        var lastTrailAt = -9f;
        var billow = new List<Puff>();
        for (var i = 0; i < BillowCount; i++) billow.Add(new Puff { Sr = s.Quad("Billow", Soft(), 0f, 0f, s.RoleZ - 0.03f - i * 0.0002f, 1f, 1f) });

        // 飛ぶ道: 発射台 → (役職名の所) → 右上の画面の外。2 次のベジェで、真ん中で役職名を通る
        var start = new Vector2(c.x - s.W * 0.3f, c.y - s.H * 0.3f);
        var end = new Vector2(c.x + s.W * 0.75f, c.y + s.H * 0.7f);
        var role = new Vector2(s.Role.x, s.Role.y);
        var ctrl = role * 2f - (start + end) * 0.5f;
        Vector2 Path(float k) => (1f - k) * (1f - k) * start + 2f * (1f - k) * k * ctrl + k * k * end;
        // 真ん中 (役職名) を通る時刻: 進み具合 k = u^1.6 が 0.5 になる時
        float Progress(float t) => Mathf.Pow(Mathf.Clamp01((t - IgniteAt) / FlyTime), 1.6f);
        var revealAt = IgniteAt + FlyTime * Mathf.Pow(0.5f, 1f / 1.6f);
        var startAngle = AngleOf(Path(0.02f) - Path(0f));

        // 役職名が熱で光る写し
        var heat = s.CloneRole("Heat", new Color(1f, 0.55f, 0.15f));
        var heatScale = heat.transform.localScale;
        var roleRenderer = s.Intro.RoleText.GetComponent<MeshRenderer>();
        bool ignited = false, revealed = false;

        return t =>
        {
            try { if (roleRenderer != null) roleRenderer.enabled = t >= revealAt; }
            catch
            {
                if (roleRenderer != null) roleRenderer.enabled = true;
                throw;
            }
            if (!ignited && t >= IgniteAt) { ignited = true; KillSound(0.7f); }
            if (!revealed && t >= revealAt) { revealed = true; Clink(0.35f); }

            foreach (var (sr, ph) in stars) sr.color = new Color(1f, 1f, 0.9f, 0.3f + 0.3f * Mathf.Sin(t * 3f + ph));

            // ミサイルの位置と向き
            var k = Progress(t);
            var pos = Path(k);
            var ang = t < IgniteAt ? startAngle : AngleOf(Path(Mathf.Min(k + 0.01f, 1f)) - Path(Mathf.Max(k - 0.01f, 0f)));
            // 点火の前は小刻みに震える (だんだん強く)
            var charge = Mathf.Clamp01(t / IgniteAt);
            if (t < IgniteAt) pos += new Vector2(Mathf.Sin(t * 97f), Mathf.Cos(t * 83f)) * s.H * 0.004f * charge;
            pivot.transform.localPosition = new Vector3(pos.x, pos.y, s.RoleZ - 0.05f);
            pivot.transform.localRotation = Quaternion.Euler(0f, 0f, ang);

            // 炎とノズルの光
            if (t < IgniteAt)
            {
                flame.color = Color.clear;
                Tint(glow, new Color(1f, 0.35f, 0.1f), 0.8f * charge * charge);
            }
            else
            {
                var flick = 0.85f + 0.15f * Mathf.Sin(t * 60f) * Mathf.Sin(t * 37f + 1f);
                flame.transform.localScale = new Vector3(flameLen * flick, flameLen * (0.9f + 0.1f * flick), 1f); // 絵の高さは幅の半分
                flame.transform.localPosition = new Vector3(-len * 0.5f - flameLen * flick * 0.42f, 0f, 0.01f);
                flame.color = Color.white;
                Tint(glow, new Color(1f, 0.85f, 0.5f), 0.9f);
            }

            // 足元の煙: 点火の前は少し漏れ、点火で左右に大きく広がる
            for (var i = 0; i < billow.Count; i++)
            {
                var b = billow[i];
                if (b.At < -1f)
                {
                    var side = i % 2 == 0 ? -1f : 1f;
                    b.At = IgniteAt - 0.25f + 0.25f * (i / (float)billow.Count);
                    b.Pos = start + new Vector2(0f, -len * 0.25f);
                    b.Drift = new Vector2(side * s.H * (0.35f + 0.5f * s.R()), s.H * 0.06f * s.R());
                    b.Size = s.H * (0.12f + 0.08f * s.R());
                }
                var age = t - b.At;
                if (age < 0f) { b.Sr.color = Color.clear; continue; }
                var a = Mathf.Clamp01(age / 1.8f);
                var spread = age < IgniteAt - b.At ? 0.1f : Ease((t - IgniteAt) / 0.6f);
                var p = b.Pos + b.Drift * spread;
                Move(b.Sr, p.x, p.y);
                var sz = b.Size * (0.4f + 0.9f * spread);
                Size(b.Sr, sz, sz);
                Tint(b.Sr, new Color(0.72f, 0.68f, 0.7f), 0.7f * (1f - a));
            }

            // 飛行機雲: 飛んでいる間、ノズルの後ろに置いていく。ふくらみながら薄れる
            var flying = t >= IgniteAt && k < 1f;
            var dir = new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad));
            if (flying && t - lastTrailAt >= TrailGap)
            {
                lastTrailAt = t;
                var pf = trail[nextTrail];
                nextTrail = (nextTrail + 1) % trail.Count;
                pf.At = t;
                pf.Pos = pos - dir * len * 0.62f;
                pf.Drift = new Vector2((s.R() - 0.5f) * 0.15f, 0.05f + 0.1f * s.R());
            }
            foreach (var pf in trail)
            {
                var age = t - pf.At;
                if (age < 0f || age > TrailLife) { pf.Sr.color = Color.clear; continue; }
                var a = age / TrailLife;
                var p = pf.Pos + pf.Drift * age;
                Move(pf.Sr, p.x, p.y);
                var sz = s.H * (0.05f + 0.13f * Ease(a * 1.5f));
                Size(pf.Sr, sz, sz);
                var col = Color.Lerp(new Color(1f, 0.7f, 0.35f), new Color(0.92f, 0.9f, 0.92f), Mathf.Clamp01(age * 6f));
                Tint(pf.Sr, col, 0.6f * (1f - a) * (1f - a));
            }

            // 揺れ (点火の瞬間が一番強い)
            var shake = t < IgniteAt ? 0.15f * charge : 0.9f * Mathf.Exp(-(t - IgniteAt) * 4f);
            s.Shake(t, shake);

            // 役職名: ミサイルが通ると、熱でオレンジに光ってから落ち着く
            var hk = t < revealAt ? 0f : 1f - Mathf.Clamp01((t - revealAt) / 0.7f);
            heat.alpha = 0.9f * hk;
            heat.transform.localScale = heatScale * (1f + 0.25f * hk * hk);
        };
    }

    private static float AngleOf(Vector2 d) => Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;

    /// <summary>
    /// ミサイルにまたがる人: この試合のだれか (自分以外。いなければ自分) の本物のクルーの絵 (帽子・服つき)。
    /// 発表の画面のクルーの見本 (PlayerPrefab) から作る。作れなければ何も出さない
    /// </summary>
    private static GameObject MakeRider(IntroStage s, GameObject pivot, float len)
    {
        try
        {
            if (s.Intro.PlayerPrefab == null) return null;
            var others = Main.AllPlayerControls.Where(p => p != null && p.Data != null && !p.AmOwner && !CustomNetObject.Is(p)).ToList();
            var data = others.Count > 0 ? others[s.Rng.Next(others.Count)].Data : PlayerControl.LocalPlayer?.Data;
            if (data == null) return null;
            var pp = UnityEngine.Object.Instantiate(s.Intro.PlayerPrefab, pivot.transform);
            pp.UpdateFromPlayerOutfit(data.DefaultOutfit, PlayerMaterial.MaskType.None, false, true);
            pp.SetFlipX(false); // 前 (右) を向く
            if (pp.cosmetics != null && pp.cosmetics.nameText != null) pp.cosmetics.nameText.gameObject.SetActive(false);
            foreach (var tr in pp.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = s.Layer;
            var scale = len * 0.22f;
            pp.transform.localScale = new Vector3(scale, scale, 1f);
            pp.transform.localPosition = new Vector3(-len * 0.06f, len * 0.11f + scale * 0.42f, -0.01f);
            return pp.gameObject;
        }
        catch (Exception ex)
        {
            Logger.Exception(ex, nameof(RocketLauncherIntro));
            return null;
        }
    }

    /******** 絵 ********/
    /// <summary>夕暮れの空: 上は紺、真ん中は紫、下は橙</summary>
    private static Texture2D SkyTexture() => IntroParts.Raw(4, 128, (_, py) =>
    {
        var v = (py + 0.5f) / 128f; // 0 = 下, 1 = 上
        Color a = new(0.95f, 0.45f, 0.2f), b = new(0.35f, 0.15f, 0.35f), top = new(0.04f, 0.05f, 0.14f);
        var col = v < 0.35f ? Color.Lerp(a, b, v / 0.35f) : Color.Lerp(b, top, (v - 0.35f) / 0.65f);
        return (col.r, col.g, col.b, 1f);
    });

    /// <summary>
    /// ミサイル (横向き・先が右): 白い胴 (上につや・下に影)・赤い先・赤い羽根 2 枚・黒いノズル・胴の黒い帯。縁はなめらか。
    /// gold なら胴が金色。絵の幅 = ミサイルの長さ、高さ = 長さの半分
    /// </summary>
    private static Texture2D MissileTexture(bool gold)
    {
        const int w = 256, h = 128;
        var bodyCol = gold ? new Color(1f, 0.82f, 0.35f) : new Color(0.94f, 0.94f, 0.96f);
        var red = new Color(0.86f, 0.18f, 0.16f);
        return IntroParts.Raw(w, h, (px, py) =>
        {
            var x = (px + 0.5f) / w - 0.5f;          // -0.5〜0.5 (長さ)
            var y = ((py + 0.5f) / h - 0.5f) * 0.5f; // 長さと同じ尺度
            const float r = 0.07f, tail = -0.36f, noseFrom = 0.2f, noseTo = 0.48f;
            // 胴と先の太さ (先は丸く細くなる)
            float radius;
            if (x < tail || x > noseTo) radius = -1f;
            else if (x <= noseFrom) radius = r;
            else { var u = (x - noseFrom) / (noseTo - noseFrom); radius = r * Mathf.Sqrt(Mathf.Max(0f, 1f - u * u)); }
            var bodyEdge = radius - Mathf.Abs(y);
            // 羽根 (後ろの上下。後ろへ流れる形)
            var finSpan = x < -0.18f && x > -0.38f ? Mathf.Min(r + (-0.18f - x) * 0.9f, 0.124f) : -1f;
            var finEdge = Mathf.Min(finSpan - Mathf.Abs(y), Mathf.Abs(y) - r * 0.5f);
            // ノズル (後ろへ広がる黒い口)
            var nozzle = x < tail && x > -0.42f ? r * (0.6f + (tail - x) * 4f) - Mathf.Abs(y) : -1f;
            const float aa = 2f / h; // なめらかにする幅
            if (bodyEdge > 0f)
            {
                var light = 1f + 0.25f * Mathf.Clamp01(y / r) - 0.45f * Mathf.Clamp01(-y / r); // 上につや・下に影
                var spec = Mathf.Abs(y - r * 0.45f) < r * 0.12f && x < noseFrom ? 0.25f : 0f;
                Color col = x > noseFrom ? red : Mathf.Abs(x + 0.02f) < 0.025f || Mathf.Abs(x + 0.08f) < 0.008f ? new Color(0.12f, 0.12f, 0.14f) : bodyCol;
                var a = Mathf.Clamp01(bodyEdge / aa);
                return (col.r * light + spec, col.g * light + spec, col.b * light + spec, a);
            }
            if (finEdge > 0f && finSpan > 0f)
            {
                var light = y > 0f ? 1.1f : 0.75f;
                return (red.r * light, red.g * light, red.b * light, Mathf.Clamp01(finEdge / aa));
            }
            if (nozzle > 0f) return (0.18f, 0.18f, 0.2f, Mathf.Clamp01(nozzle / aa));
            return (0f, 0f, 0f, 0f);
        });
    }

    /// <summary>炎 (右が根元で、左へ細く伸びる)。真ん中は白っぽい黄色、外側は橙、先は赤く薄れる</summary>
    private static Texture2D FlameTexture()
    {
        const int w = 128, h = 64;
        return IntroParts.Raw(w, h, (px, py) =>
        {
            var u = 1f - (px + 0.5f) / w;   // 0 = 根元 (右), 1 = 先 (左)
            var y = ((py + 0.5f) / h - 0.5f) * 2f;
            var width = 0.85f * (1f - u) * (0.6f + 0.4f * Mathf.Sqrt(Mathf.Max(0f, 1f - u)));
            if (width <= 0.001f) return (0f, 0f, 0f, 0f);
            var d = Mathf.Abs(y) / width;    // 0 = 真ん中, 1 = 縁
            if (d >= 1f) return (0f, 0f, 0f, 0f);
            var core = Mathf.Clamp01(1f - d * 1.3f) * Mathf.Clamp01(1f - u * 1.1f);
            var r = 1f;
            var g = 0.5f + 0.5f * core;
            var b = 0.15f + 0.85f * core;
            var a = Mathf.Min(1f, (1f - d * d) * (1f - u * u) * 1.2f);
            return (r, g, b, a);
        });
    }
}
