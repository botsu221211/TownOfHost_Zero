using System;
using System.Collections;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using TMPro;
using UnityEngine;

using TownOfHostY.Roles.Core;

namespace TownOfHostY.Modules;

/// <summary>
/// サムライを引いたホストの役職の発表の演出 (TOH_Zero・MoreRolesPlus の特別枠の発表に寄せたもの)。
/// MOD を入れているホストの画面だけ (ゲストの画面には絵を出せない)。試合には影響しない。
///   0.0 秒  発表の後ろが夜明け前の空に沈む (星・揺れるオーロラ・下に青から桃の帯・右上に月・舞う光の粒)
///   0.35 秒 役職名の後ろに刀の印 (輪と光の十字) が浮かぶ
///   0.6 秒  役職名の上におふざけの肩書き (JokeTitles から 1 つ)、0.8 秒 下に「【月をも断つ者】」(青から桃のグラデーション)
///   1.0 秒  白い斬撃が月を斬り、画面が白く光る (ガードの「カキン」の音)。月が真っ二つに割れてずれ落ちる
/// 切れ込み (どちらも 10 回に 1 回・乱れ斬りなら 100 回に 1 回): 斬る前から月に斬る線の切れ込みが見えている
/// 乱れ斬り (10 回に 1 回): 0.11 秒おきに 5 回斬り、月が欠片に砕けて散る。二つ名は「【月を千々に斬る者】」
/// 絵は全部ここで作る (画像ファイルは使わない)。発表の画面の子にするので、発表が消えると一緒に消える
/// </summary>
public static class SamuraiIntro
{
    private const float SkyIn = 0.3f, MarkAt = 0.35f, MarkIn = 0.4f, TitleAt = 0.6f, NameAt = 0.8f, TextIn = 0.25f;
    private const float SlashAt = 1.0f, SlashGrow = 0.1f, SlashFade = 0.55f, FlashFade = 0.3f;
    private const float MoonCutAngle = 28f, SplitAt = 0.12f, SplitTime = 0.9f;
    // 乱れ斬り (10 回に 1 回・サムライのテストモード中は毎回): 月を何度も斬り、月が欠片に砕けて散る
    private const float RareChance = 0.1f, RareChanceTest = 1f, RareGap = 0.11f;
    private const int RareCuts = 5;
    // 切れ込み (それぞれ 10 回に 1 回・テストモード中は毎回): 斬る前から月に斬る線の切れ込みが入っている (ネタバレ)
    private const float SpoilerChance = 0.1f, SpoilerChanceTest = 1f;
    private const int StarCount = 40, CurtainCount = 5, MoteCount = 18;
    private const float MarkAlpha = 0.6f;
    /// <summary>役職名の上の肩書き (おふざけ)。毎回この中から 1 つ選ぶ</summary>
    private static readonly string[] JokeTitles =
    {
        "自称・剣豪", "剣道部 (幽霊部員)", "週末だけ侍", "包丁検定 3 級", "刀は百均",
        "ちょんまげ未経験", "通りすがりの侍", "峰打ちしか知らない", "見習い (3 日目)", "侍 (仮)",
    };
    private const float SlashAspect = 128f / 16f; // 斬撃の絵の横 ÷ 縦 (高さを localScale で決める時に掛ける)

    /// <summary>発表 (IntroCutscene.ShowRole の前) から呼ぶ。ホストがサムライの時だけ演出を始める</summary>
    public static void TryPlay(IntroCutscene intro)
    {
        try
        {
            if (intro == null || PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.GetCustomRole() != CustomRoles.Samurai) return;
            intro.StartCoroutine(Co(intro).WrapToIl2Cpp());
        }
        catch (Exception ex) { Logger.Exception(ex, nameof(SamuraiIntro)); }
    }

    private static IEnumerator Co(IntroCutscene intro)
    {
        // 役職名の字が入るのを待つ (SetUpRoleTextPatch が 0.01 秒後に書き換える)
        yield return new WaitForSeconds(0.05f);
        Parts parts = null;
        try { parts = Build(intro); }
        catch (Exception ex) { Logger.Exception(ex, nameof(SamuraiIntro)); }
        if (parts == null) yield break;
        Logger.Info($"サムライの発表の演出を始めた (乱れ斬り={parts.Rare}・切れ込み={parts.Spoiler}・欠片={parts.Pieces.Count})", nameof(SamuraiIntro));

        var t0 = Time.time;
        var sounded = 0;
        // 空は発表が消えるまで動かす (星の瞬き・オーロラの揺れ)
        while (intro != null && parts.Root != null)
        {
            try { Step(parts, Time.time - t0, ref sounded); }
            catch (Exception ex) { Logger.Exception(ex, nameof(SamuraiIntro)); yield break; }
            yield return null;
        }
    }

    private sealed class Parts
    {
        public GameObject Root;
        public float W, H;
        public SpriteRenderer Night, NightLow, DawnBlue, DawnPink, MoonWhole, MarkGlow, Mark, Flash;
        public bool Rare, Spoiler;
        public readonly System.Collections.Generic.List<Piece> Pieces = new();
        public readonly System.Collections.Generic.List<SlashFx> Slashes = new();
        public float SplitStart;
        public SpriteRenderer[] Stars = new SpriteRenderer[StarCount], Curtains = new SpriteRenderer[CurtainCount], Motes = new SpriteRenderer[MoteCount];
        public float[] StarA = new float[StarCount], StarF = new float[StarCount], StarP = new float[StarCount];
        public float[] CurtainX = new float[CurtainCount], CurtainF = new float[CurtainCount], CurtainA = new float[CurtainCount];
        public Color[] CurtainC = new Color[CurtainCount];
        public Vector2[] MoteStart = new Vector2[MoteCount];
        public float[] MoteSpeed = new float[MoteCount], MoteA = new float[MoteCount];
        public float CurtainY, MoteZ, MarkScale;
        public TextMeshPro Title, Epithet;
        public Vector3 MoonPos, Center;
        public float MoonSize, SlashLen;
    }

    /// <summary>月を斬る線 (Offset は月の真ん中からのずれ・月の半径を 1 とする)</summary>
    private struct Cut { public float Angle, Offset; }
    /// <summary>月の欠片 (斬った後に Move だけずれ、Rot 度だけ回る)</summary>
    private sealed class Piece { public SpriteRenderer Sr; public Vector3 Move; public float Rot; }
    private sealed class SlashFx { public SpriteRenderer Line, Glow; public float At; }

    private static Parts Build(IntroCutscene intro)
    {
        var cam = Camera.main;
        if (cam == null || intro.RoleText == null) return null;
        var tf = intro.transform;
        var scale = tf.lossyScale.y > 0.0001f ? tf.lossyScale.y : 1f;
        var h = cam.orthographicSize * 2f / scale + 0.4f;
        var w = h * cam.aspect + 0.4f;
        var c = tf.InverseTransformPoint(cam.transform.position);
        var rt = intro.RoleText.transform;
        intro.RoleText.ForceMeshUpdate();
        var rp = tf.InverseTransformPoint(rt.TransformPoint(intro.RoleText.textBounds.center));
        var rz = tf.InverseTransformPoint(rt.position).z;
        var layer = intro.RoleText.gameObject.layer;
        // 空は発表の黒い幕の手前・人より奥 (幕より奥だと隠れ、人より手前だと人が沈む)
        var black = tf.Find("FrontMost");
        var z = black != null ? black.localPosition.z - 1.5f : rz + 2f;

        var root = new GameObject("ZeroSamuraiIntro") { layer = layer };
        root.transform.SetParent(tf, false);
        var p = new Parts { Root = root, W = w, H = h, Center = new Vector3(c.x, c.y, z) };
        var rng = new System.Random();

        // 夜の地と、下ほど紫がかる空
        p.Night = Quad(root, "Night", Solid(), c.x, c.y, z, w, h, layer);
        p.NightLow = Quad(root, "NightLow", Tex(4, 64, (x, y) => { var k = Mathf.Clamp01(0.5f - y); return k * k * (3f - 2f * k); }), c.x, c.y - h * 0.2f, z - 0.01f, w, h * 0.6f, layer);
        // 星
        var dot = Tex(16, 16, (x, y) => { var d = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y) * 2f); return d * d; });
        for (var i = 0; i < StarCount; i++)
        {
            var sx = c.x + ((float)rng.NextDouble() - 0.5f) * w;
            var sy = c.y + h * (-0.2f + 0.7f * (float)rng.NextDouble());
            var sz = 0.03f + 0.05f * (float)rng.NextDouble();
            p.Stars[i] = Quad(root, "Star", dot, sx, sy, z - 0.02f, sz, sz, layer);
            p.StarA[i] = 0.35f + 0.65f * (float)rng.NextDouble();
            p.StarF[i] = 0.6f + 1.6f * (float)rng.NextDouble();
            p.StarP[i] = (float)rng.NextDouble() * 6.283f;
        }
        // オーロラ (画面の上半分・下の縁がいちばん明るい)
        var curtain = Tex(32, 128, (x, y) =>
        {
            var hx = Mathf.Clamp01(1f - Mathf.Abs(x) * 2f);
            hx = hx * hx * (3f - 2f * hx);
            var v = y + 0.5f;
            return hx * Mathf.Clamp01(v / 0.08f) * Mathf.Pow(Mathf.Clamp01(1f - v), 1.6f) * (0.9f + 0.1f * Mathf.Sin(x * 22f + y * 6f));
        });
        Color[] pal = { new(0.36f, 1f, 0.69f, 1f), new(0.44f, 0.88f, 1f, 1f), new(0.7f, 0.55f, 1f, 1f) };
        p.CurtainY = c.y + h * 0.16f;
        for (var i = 0; i < CurtainCount; i++)
        {
            var cw = w * (0.3f + 0.16f * (float)rng.NextDouble());
            p.CurtainX[i] = c.x + w * (-0.4f + 0.8f * (i + 0.5f) / CurtainCount) + ((float)rng.NextDouble() - 0.5f) * w * 0.06f;
            p.CurtainF[i] = 0.25f + 0.15f * (float)rng.NextDouble();
            p.CurtainA[i] = 0.24f + 0.16f * (float)rng.NextDouble();
            p.CurtainC[i] = pal[i % 3];
            p.Curtains[i] = Quad(root, "Curtain", curtain, p.CurtainX[i], p.CurtainY, z - 0.03f, cw, h * 0.62f, layer);
        }
        // 夜明けの帯 (下の 18%・左が青で右が桃)
        var bh = h * 0.18f;
        p.DawnBlue = Quad(root, "DawnBlue", Tex(64, 32, (x, y) => Dawn(x, y, true)), c.x, c.y - h * 0.5f + bh * 0.5f, z - 0.04f, w, bh, layer);
        p.DawnPink = Quad(root, "DawnPink", Tex(64, 32, (x, y) => Dawn(x, y, false)), c.x, c.y - h * 0.5f + bh * 0.5f, z - 0.045f, w, bh, layer);
        // 月 (右上)。斬るまでは切れ目のない 1 枚を出し、斬った瞬間に欠片へ替える (欠片を重ねると境目に細い切れ込みが見えるため)
        p.MoonSize = h * 0.26f;
        p.MoonPos = new Vector3(c.x + w * 0.32f, c.y + h * 0.26f, z - 0.05f);
        p.Rare = UnityEngine.Random.value < (Roles.Neutral.Samurai.TestMode ? RareChanceTest : RareChance);
        p.Spoiler = UnityEngine.Random.value < (Roles.Neutral.Samurai.TestMode ? SpoilerChanceTest : SpoilerChance);
        var cuts = p.Rare ? RandomCuts(rng) : new[] { new Cut { Angle = MoonCutAngle, Offset = 0f } };
        p.MoonWhole = Quad(root, "MoonWhole", MoonTexture(_ => true), p.MoonPos.x, p.MoonPos.y, p.MoonPos.z, p.MoonSize, p.MoonSize, layer);
        BuildPieces(p, root, cuts, rng, layer);
        // 舞う光の粒 (右上から左下へゆっくり流れる)
        p.MoteZ = z - 0.06f;
        for (var i = 0; i < MoteCount; i++)
        {
            p.MoteStart[i] = new Vector2((float)rng.NextDouble(), (float)rng.NextDouble());
            p.MoteSpeed[i] = 0.03f + 0.05f * (float)rng.NextDouble();
            p.MoteA[i] = 0.3f + 0.5f * (float)rng.NextDouble();
            var ms = 0.04f + 0.04f * (float)rng.NextDouble();
            p.Motes[i] = Quad(root, "Mote", dot, 0f, 0f, p.MoteZ, ms * 1.6f, ms, layer);
            p.Motes[i].transform.localRotation = Quaternion.Euler(0f, 0f, (float)rng.NextDouble() * 360f);
        }
        // 刀の印 (役職名の後ろ)
        var markH = h * 0.42f;
        p.MarkGlow = Quad(root, "MarkGlow", dot, rp.x, rp.y, z - 0.07f, markH * 1.5f, markH * 1.5f, layer);
        p.Mark = Quad(root, "Mark", MarkTexture(), rp.x, rp.y, z - 0.08f, markH, markH, layer);
        p.MarkScale = markH;

        // 「あなたのロールは」は印と題に重なるので消す
        if (intro.YouAreText != null) intro.YouAreText.gameObject.SetActive(false);
        var src = intro.RoleBlurbText != null ? intro.RoleBlurbText : intro.RoleText;
        p.Title = CloneText(src, root, "Title", layer);
        p.Title.text = JokeTitles[rng.Next(JokeTitles.Length)];
        p.Title.fontSize = src.fontSize * 0.85f;
        p.Title.color = new Color(0.86f, 0.9f, 1f, 0f);
        p.Epithet = CloneText(src, root, "Epithet", layer);
        p.Epithet.text = p.Rare ? "【月を千々に斬る者】" : "【月をも断つ者】";
        p.Epithet.fontSize = src.fontSize * 1.25f;
        p.Epithet.fontStyle = FontStyles.Bold;
        p.Epithet.color = new Color(1f, 1f, 1f, 0f); // 元の字の色がグラデーションに掛かるので白に
        p.Epithet.enableVertexGradient = true;
        Color blue = new(0.5f, 0.78f, 1f, 1f), pink = new(1f, 0.6f, 0.82f, 1f);
        p.Epithet.colorGradient = new VertexGradient(blue, pink, blue, pink);
        var half = intro.RoleText.textBounds.extents.y * rt.lossyScale.y / scale;
        PlaceAt(p.Title, tf, rp.x, rp.y + half + 0.32f, rz);
        PlaceAt(p.Epithet, tf, rp.x, rp.y - half - 0.22f, rz);

        // 斬撃 (白い線と青い光)。月を通る
        p.SlashLen = w * 1.1f;
        var slashTex = Tex(128, 16, (x, y) =>
        {
            var vy = 1f - Mathf.Abs(y) * 2f;
            var vx = Mathf.Clamp01((0.5f - Mathf.Abs(x)) / 0.25f); // 両端は細く消える
            return Mathf.Clamp01(vy * vy * 1.6f) * vx;
        });
        for (var n = 0; n < cuts.Length; n++)
        {
            var ca = cuts[n].Angle * Mathf.Deg2Rad;
            var through = p.MoonPos + new Vector3(-Mathf.Sin(ca), Mathf.Cos(ca), 0f) * cuts[n].Offset * p.MoonSize * 0.5f;
            var fx = new SlashFx
            {
                At = SlashAt + n * RareGap,
                Glow = Quad(root, "SlashGlow", slashTex, through.x, through.y, rz - 0.25f - n * 0.01f, 0f, 0.28f, layer),
                Line = Quad(root, "Slash", slashTex, through.x, through.y, rz - 0.3f - n * 0.01f, 0f, 0.07f, layer),
            };
            fx.Line.transform.localRotation = fx.Glow.transform.localRotation = Quaternion.Euler(0f, 0f, cuts[n].Angle);
            p.Slashes.Add(fx);
        }
        p.SplitStart = p.Slashes[^1].At + SplitAt;
        if (p.Rare) p.SlashLen = w * 0.8f;
        // 斬った瞬間の白い光 (一番手前)
        p.Flash = Quad(root, "Flash", Solid(), c.x, c.y, rz - 0.5f, w, h, layer);
        return p;
    }

    private static void Step(Parts p, float t, ref int sounded)
    {
        // 夜の地は最初から出す (発表の黒い板の代わり)
        var k = Mathf.Clamp01(t / SkyIn);
        p.Night.color = new Color(0.02f, 0.027f, 0.06f, 1f);
        p.NightLow.color = new Color(0.1f, 0.063f, 0.19f, k);
        p.DawnBlue.color = new Color(0.33f, 0.62f, 1f, 0.62f * k);
        p.DawnPink.color = new Color(1f, 0.55f, 0.78f, 0.62f * k);
        // 切れ込みの時は、斬る前から欠片を並べて出す (欠片の境目が細い切れ込みに見える)
        var cut = t >= SlashAt || p.Spoiler;
        p.MoonWhole.color = new Color(1f, 1f, 1f, cut ? 0f : k);
        foreach (var pc in p.Pieces) pc.Sr.color = new Color(1f, 1f, 1f, cut ? k : 0f);
        for (var i = 0; i < StarCount; i++)
        {
            var tw = 0.55f + 0.45f * Mathf.Sin(t * p.StarF[i] * 6.283f + p.StarP[i]);
            p.Stars[i].color = new Color(1f, 1f, 1f, p.StarA[i] * tw * k);
        }
        // オーロラ: 0.2 秒から出て、左右に揺れながら明滅する
        var ck = Mathf.Clamp01((t - 0.2f) / 0.6f);
        for (var i = 0; i < CurtainCount; i++)
        {
            var ph = t * p.CurtainF[i] * 6.283f + i * 1.7f;
            var tr = p.Curtains[i].transform;
            tr.localPosition = new Vector3(p.CurtainX[i] + 0.3f * Mathf.Sin(ph), p.CurtainY, tr.localPosition.z);
            tr.localRotation = Quaternion.Euler(0f, 0f, (i % 2 == 0 ? 9f : -7f) + 4f * Mathf.Sin(ph * 0.7f + 0.5f));
            var cc = p.CurtainC[i];
            p.Curtains[i].color = new Color(cc.r, cc.g, cc.b, p.CurtainA[i] * (0.7f + 0.3f * Mathf.Sin(ph * 1.3f + 2f)) * ck);
        }
        // 光の粒
        for (var i = 0; i < MoteCount; i++)
        {
            var u = Frac(p.MoteStart[i].x - t * p.MoteSpeed[i]);
            var v = Frac(p.MoteStart[i].y - t * p.MoteSpeed[i] * 0.6f);
            p.Motes[i].transform.localPosition = new Vector3(p.Center.x + (u - 0.5f) * p.W, p.Center.y + (v - 0.5f) * p.H, p.MoteZ);
            p.Motes[i].color = new Color(0.85f, 0.92f, 1f, p.MoteA[i] * k);
        }
        // 刀の印: 少し小さい所から大きくなりながら浮かぶ
        var mk = Ease((t - MarkAt) / MarkIn);
        p.MarkGlow.color = new Color(0.55f, 0.8f, 1f, 0.4f * mk * (0.85f + 0.15f * Mathf.Sin(t * 2.1f)));
        p.Mark.color = new Color(1f, 1f, 1f, MarkAlpha * mk);
        var ms = p.MarkScale * (0.92f + 0.08f * mk);
        p.Mark.transform.localScale = new Vector3(ms, ms, 1f);
        // 題は字の間を詰めながら、二つ名は少し大きい所から縮みながら出る
        var tk = Ease((t - TitleAt) / TextIn);
        p.Title.alpha = tk;
        p.Title.characterSpacing = 40f - 25f * tk;
        var nk = Ease((t - NameAt) / TextIn);
        p.Epithet.alpha = nk;
        var ns = 1.15f - 0.15f * nk;
        p.Epithet.transform.localScale = new Vector3(ns, ns, 1f);

        // 斬撃: 1 本ずつ、線が一瞬で伸びて少し残って消える。出るたびに「カキン」
        var last = -1f;
        for (var n = 0; n < p.Slashes.Count; n++)
        {
            var fx = p.Slashes[n];
            var st = t - fx.At;
            if (st < 0f)
            {
                fx.Line.color = fx.Glow.color = Color.clear;
                continue;
            }
            last = st;
            if (sounded <= n)
            {
                sounded = n + 1;
                PlayClink(p.Rare ? 0.8f : 1f);
            }
            var grow = Mathf.Clamp01(st / SlashGrow);
            var fade = 1f - Mathf.Clamp01((st - SlashGrow) / SlashFade);
            fx.Line.transform.localScale = new Vector3(p.SlashLen * grow, 0.07f * SlashAspect * (0.6f + 0.4f * fade), 1f);
            fx.Glow.transform.localScale = new Vector3(p.SlashLen * grow, 0.28f * SlashAspect * (0.5f + 0.5f * fade), 1f);
            fx.Line.color = new Color(1f, 1f, 1f, fade);
            fx.Glow.color = new Color(0.55f, 0.75f, 1f, fade * 0.5f);
        }
        // 白い光は最後に出た斬撃から (乱れ斬りは途中は弱く、最後の 1 本で強く)
        var lastIsFinal = sounded >= p.Slashes.Count;
        var flashA = !p.Rare || lastIsFinal ? 0.65f : 0.3f;
        p.Flash.color = last < 0f ? Color.clear : new Color(1f, 1f, 1f, flashA * (1f - Mathf.Clamp01(last / FlashFade)));

        // 月の欠片がずれて散る
        var sk = Ease((t - p.SplitStart) / SplitTime);
        foreach (var pc in p.Pieces)
        {
            pc.Sr.transform.localPosition = p.MoonPos + pc.Move * sk;
            pc.Sr.transform.localRotation = Quaternion.Euler(0f, 0f, pc.Rot * sk);
        }
    }

    private static void PlayClink(float volume)
    {
        // 守護天使のガードの「カキン」(無ければキルの音)
        var clip = RoleManager.Instance != null && RoleManager.Instance.protectAnim != null ? RoleManager.Instance.protectAnim.UseSound : null;
        if (clip == null && PlayerControl.LocalPlayer != null) clip = PlayerControl.LocalPlayer.KillSfx;
        if (clip != null) SoundManager.Instance.PlaySound(clip, false, volume);
    }

    /// <summary>乱れ斬りの線: 向きを散らし (だいたい 36 度ずつ)、真ん中から少しずらす</summary>
    private static readonly int[] Order = { 0, 3, 1, 4, 2 }; // 続けて斬る線の向きが大きく変わる順 (0・108・36・144・72 度)
    private static Cut[] RandomCuts(System.Random rng)
    {
        var cuts = new Cut[RareCuts];
        var baseAngle = (float)rng.NextDouble() * 180f;
        for (var i = 0; i < RareCuts; i++)
            cuts[i] = new Cut
            {
                Angle = baseAngle + Order[i % Order.Length] * (180f / RareCuts) + ((float)rng.NextDouble() - 0.5f) * 20f,
                Offset = ((float)rng.NextDouble() - 0.5f) * 0.7f,
            };
        return cuts;
    }

    /// <summary>斬る線で月を欠片に分ける。1 本 (ふつう) は上下にずれ、乱れ斬りは欠片が真ん中から外へ散って少し落ちる</summary>
    private static void BuildPieces(Parts p, GameObject root, Cut[] cuts, System.Random rng, int layer)
    {
        var region = new int[MoonTex * MoonTex];
        var center = (MoonTex - 1) / 2f;
        var sums = new System.Collections.Generic.Dictionary<int, Vector3>(); // 欠片ごとの (u の和, v の和, 数)
        for (var y = 0; y < MoonTex; y++)
            for (var x = 0; x < MoonTex; x++)
            {
                float u = (x - center) / center, v = (y - center) / center;
                var id = 0;
                for (var n = 0; n < cuts.Length; n++)
                {
                    var a = cuts[n].Angle * Mathf.Deg2Rad;
                    if (u * -Mathf.Sin(a) + v * Mathf.Cos(a) - cuts[n].Offset >= 0f) id |= 1 << n;
                }
                region[y * MoonTex + x] = id;
                if (u * u + v * v < 0.45f * 0.45f)
                {
                    sums.TryGetValue(id, out var sum);
                    sums[id] = sum + new Vector3(u, v, 1f);
                }
            }
        var m = p.MoonSize;
        foreach (var id in new System.Collections.Generic.HashSet<int>(region))
        {
            var sr = Quad(root, "MoonPiece", MoonTexture(i => region[i] == id), p.MoonPos.x, p.MoonPos.y, p.MoonPos.z, m, m, layer);
            Vector3 move;
            float rot;
            if (!p.Rare)
            {
                var a = MoonCutAngle * Mathf.Deg2Rad;
                var along = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                var normal = new Vector3(-Mathf.Sin(a), Mathf.Cos(a), 0f);
                var upper = (id & 1) != 0;
                move = (upper ? normal * 0.06f + along * 0.1f : -normal * 0.06f - along * 0.14f + Vector3.down * 0.1f) * m;
                rot = upper ? 0f : -6f;
            }
            else
            {
                // 欠片の重心の向きへ散る (重心が真ん中に近い欠片は好きな向きへ)
                var dir = sums.TryGetValue(id, out var sum) && sum.z > 0f ? new Vector2(sum.x / sum.z, sum.y / sum.z) : Vector2.zero;
                if (dir.sqrMagnitude < 0.0004f) dir = UnityEngine.Random.insideUnitCircle;
                dir = dir.normalized;
                move = (new Vector3(dir.x, dir.y, 0f) * (0.1f + 0.08f * (float)rng.NextDouble()) + Vector3.down * (0.03f + 0.07f * (float)rng.NextDouble())) * m;
                rot = ((float)rng.NextDouble() - 0.5f) * 40f;
            }
            p.Pieces.Add(new Piece { Sr = sr, Move = move, Rot = rot });
        }
    }

    private static float Ease(float x)
    {
        x = Mathf.Clamp01(x);
        return 1f - (1f - x) * (1f - x);
    }

    private static float Frac(float x) => x - Mathf.Floor(x);

    // 下ほど濃い帯。左の絵は左が濃く、右の絵は右が濃い (重ねて横のグラデーションにする)
    private static float Dawn(float x, float y, bool left)
    {
        var v = Mathf.Clamp01(0.5f - y);
        var side = Mathf.Min(1f, left ? Mathf.Clamp01(0.75f - x) : Mathf.Clamp01(0.75f + x));
        return v * v * side;
    }

    /******** 絵を作る ********/
    /// <summary>大きさ w × h の板を置く (絵の大きさによらない)</summary>
    private static SpriteRenderer Quad(GameObject parent, string name, Texture2D tex, float x, float y, float z, float w, float h, int layer)
    {
        var go = new GameObject(name) { layer = layer };
        go.transform.SetParent(parent.transform, false);
        go.transform.localPosition = new Vector3(x, y, z);
        var sr = go.AddComponent<SpriteRenderer>();
        // 1 単位 = 絵の幅・高さ (大きさは localScale で決める)
        sr.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
        go.transform.localScale = new Vector3(w, h * tex.width / tex.height, 1f);
        sr.color = Color.clear;
        return sr;
    }

    private static void PlaceAt(TextMeshPro tmp, Transform space, float x, float y, float z)
    {
        var t = tmp.transform;
        t.localPosition = new Vector3(x, y, z);
        tmp.ForceMeshUpdate();
        var c = space.InverseTransformPoint(t.TransformPoint(tmp.textBounds.center));
        t.localPosition = new Vector3(x - (c.x - x), y - (c.y - y), z);
    }

    private static TextMeshPro CloneText(TextMeshPro src, GameObject parent, string name, int layer)
    {
        var go = UnityEngine.Object.Instantiate(src.gameObject, parent.transform);
        go.name = name;
        go.layer = layer;
        for (var i = go.transform.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(go.transform.GetChild(i).gameObject);
        var tmp = go.GetComponent<TextMeshPro>();
        tmp.enableWordWrapping = false;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.alpha = 0f;
        return tmp;
    }

    private static Texture2D NewTexture(int w, int h) => new(w, h, TextureFormat.ARGB32, false)
    {
        filterMode = FilterMode.Bilinear,
        wrapMode = TextureWrapMode.Clamp,
    };

    /// <summary>白い絵。alpha(x, y) の x・y は -0.5 〜 0.5 (真ん中が 0)</summary>
    private static Texture2D Tex(int w, int h, Func<float, float, float> alpha)
    {
        var tex = NewTexture(w, h);
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(alpha((x + 0.5f) / w - 0.5f, (y + 0.5f) / h - 0.5f))));
        tex.Apply();
        return tex;
    }

    private static Texture2D Solid() => Tex(4, 4, (_, _) => 1f);

    /// <summary>刀の印: 青い輪と目盛り、真ん中に縦長の光の十字 (金)、斜めに小さな十字</summary>
    private static Texture2D MarkTexture()
    {
        const int S = 192;
        var tex = NewTexture(S, S);
        Color gold = new(1f, 0.9f, 0.62f, 1f), ring = new(0.62f, 0.8f, 1f, 1f);
        for (var y = 0; y < S; y++)
            for (var x = 0; x < S; x++)
            {
                var u = (x + 0.5f) / S * 2f - 1f;
                var v = (y + 0.5f) / S * 2f - 1f;
                var r = Mathf.Sqrt(u * u + v * v);
                var ang = Mathf.Atan2(v, u) * Mathf.Rad2Deg;
                // 輪 (太い外の輪・細い内の輪・外側の目盛り)
                var ringA = Band(r, 0.66f, 0.025f) + 0.5f * Band(r, 0.52f, 0.012f);
                var tick = Mathf.Abs(Mathf.DeltaAngle(ang, Mathf.Round(ang / 15f) * 15f)) < 1.6f ? Band(r, 0.74f, 0.035f) : 0f;
                ringA = Mathf.Clamp01(ringA + tick * 0.8f);
                // 光の十字 (縦に長い 4 本の刃) と斜めの小さな刃
                var star = Mathf.Max(Diamond(u, v, 0.1f, 0.95f), Diamond(u, v, 0.5f, 0.09f));
                var ru = (u + v) * 0.7071f;
                var rv = (v - u) * 0.7071f;
                star = Mathf.Max(star, 0.7f * Mathf.Max(Diamond(ru, rv, 0.05f, 0.36f), Diamond(ru, rv, 0.36f, 0.05f)));
                var col = star > ringA ? gold : ring;
                tex.SetPixel(x, y, new Color(col.r, col.g, col.b, Mathf.Clamp01(Mathf.Max(star, ringA))));
            }
        tex.Apply();
        return tex;
    }

    private static float Band(float r, float at, float width) => Mathf.Clamp01(1f - Mathf.Abs(r - at) / width);

    private static float Diamond(float u, float v, float halfW, float halfH)
    {
        var d = Mathf.Abs(u) / halfW + Mathf.Abs(v) / halfH;
        return Mathf.Clamp01((1f - d) * 6f);
    }

    private const int MoonTex = 128;

    /// <summary>月: 淡い黄色の円と、まわりの光。include(画素の番号 = y × 幅 + x) が true の画素だけ描く</summary>
    private static Texture2D MoonTexture(Func<int, bool> include)
    {
        const int S = MoonTex;
        var tex = NewTexture(S, S);
        var center = (S - 1) / 2f;
        for (var y = 0; y < S; y++)
            for (var x = 0; x < S; x++)
            {
                if (!include(y * S + x))
                {
                    tex.SetPixel(x, y, Color.clear);
                    continue;
                }
                var d = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center)) / center; // 0 = 真ん中・1 = 端
                float al;
                if (d < 0.42f) al = 1f;
                else if (d < 0.45f) al = 1f - (d - 0.42f) / 0.03f * 0.6f;
                else al = Mathf.Clamp01(0.4f * (1f - (d - 0.45f) / 0.55f)) * 0.6f; // 光
                var body = d < 0.45f;
                tex.SetPixel(x, y, body ? new Color(1f, 0.96f, 0.82f, al) : new Color(0.85f, 0.9f, 1f, al));
            }
        tex.Apply();
        return tex;
    }
}
