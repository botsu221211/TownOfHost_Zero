using System;
using TownOfHostZero.Modules;
using UnityEngine;

namespace TownOfHostZero;

/// <summary>
/// 設定画面の近未来風の見た目 (TOH_Zero)
///   ・ボタンや行の絵: 縁が光る半透明の角丸の四角 (SpriteRenderer の色で塗ると、縁は明るく・中は暗くなる)
///   ・パネル: うすい格子・四隅のかぎ括弧・上から下へ流れる走査線
/// </summary>
public static partial class ZeroSettingUI
{
    private const int NeonTexSize = 64;
    private const float NeonPpu = 280f; // 縁の線 3px → 画面で 2px くらい
    private static Sprite neonSprite, gridSprite, lineSprite, scanSprite;
    private static Transform scanLine;
    private static SpriteRenderer gridRenderer;
    // パネルの範囲 (宇宙の背景と同じ。GameSettingMenu 内の座標)
    private const float PanelLeft = -5.0f, PanelRight = 4.94f, PanelTop = 2.4f, PanelBottom = -2.7f;
    private static readonly Color NeonCyan = new(0.35f, 0.9f, 1f, 1f);

    /// <summary>縁が光る角丸の四角 (白。色で塗って使う)</summary>
    public static Sprite NeonSprite()
    {
        if (neonSprite != null) return neonSprite;
        try
        {
            const int S = NeonTexSize;
            const float R = 14f, Line = 3f, Glow = 9f;
            var tex = IntroParts.Raw(S, S, (x, y) =>
            {
                // 角丸の四角の縁までの距離 (中がマイナス)
                float px = Math.Abs(x + 0.5f - S / 2f) - (S / 2f - R - 0.5f);
                float py = Math.Abs(y + 0.5f - S / 2f) - (S / 2f - R - 0.5f);
                float ox = Math.Max(px, 0f), oy = Math.Max(py, 0f);
                float d = (float)Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(px, py), 0f) - R;
                if (d > 1f) return (0f, 0f, 0f, 0f);
                float inside = -d;
                float edge = Math.Clamp(1f - d, 0f, 1f); // 外側のふちをなめらかに
                if (inside < Line) return (1f, 1f, 1f, edge);
                float t = Math.Clamp((inside - Line) / Glow, 0f, 1f);
                float top = (float)y / S; // 上ほど少し明るい
                float v = 0.95f + (0.22f + 0.1f * top - 0.95f) * t;
                float a = 0.95f + (0.62f - 0.95f) * t;
                return (v, v, v, a);
            });
            tex.wrapMode = TextureWrapMode.Clamp;
            neonSprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), NeonPpu, 0, SpriteMeshType.FullRect, new Vector4(20, 20, 20, 20));
            neonSprite.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
        }
        catch (Exception ex) { Logger.Exception(ex, "ZeroSettingUI.Neon"); }
        return neonSprite;
    }

    private static Sprite MakeSprite(Texture2D tex, float ppu, TextureWrapMode wrap = TextureWrapMode.Clamp)
    {
        tex.wrapMode = wrap;
        var s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect);
        s.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
        return s;
    }

    /// <summary>パネルに格子・四隅の印・走査線を足す (宇宙の背景のすぐ前)</summary>
    private static void AddNeonDecor(GameSettingMenu menu, SpriteRenderer bg)
    {
        try
        {
            gridSprite ??= MakeSprite(IntroParts.Raw(32, 32, (x, y) =>
            {
                bool line = x == 0 || y == 0;
                bool dot = x == 0 && y == 0;
                return (0.4f, 0.85f, 1f, dot ? 0.5f : line ? 0.16f : 0f);
            }), 64f, TextureWrapMode.Repeat); // 0.5 ごとの格子
            lineSprite ??= MakeSprite(IntroParts.Solid(), 4f);
            scanSprite ??= MakeSprite(IntroParts.Raw(4, 64, (_, y) =>
            {
                float t = 1f - Math.Abs(y + 0.5f - 32f) / 32f; // 真ん中が明るい帯
                return (0.5f, 0.92f, 1f, 0.16f * t * t);
            }), 64f);

            float z = bg.transform.localPosition.z - 0.01f;
            float cx = (PanelLeft + PanelRight) / 2f, cy = (PanelTop + PanelBottom) / 2f;
            float w = PanelRight - PanelLeft, h = PanelTop - PanelBottom;

            gridRenderer = Piece(menu.transform, "ZeroNeonGrid", gridSprite, new Vector3(cx, cy, z), bg);
            gridRenderer.drawMode = SpriteDrawMode.Tiled;
            gridRenderer.size = new Vector2(w, h);

            var scan = Piece(menu.transform, "ZeroNeonScan", scanSprite, new Vector3(cx, PanelTop, z - 0.005f), bg);
            scan.drawMode = SpriteDrawMode.Sliced; // 横にだけ伸ばす
            scan.size = new Vector2(w, 0.9f);
            scanLine = scan.transform;

            // 四隅のかぎ括弧
            const float Arm = 0.45f, Thick = 0.025f, Inset = 0.06f;
            foreach (var (sx, sy) in new[] { (-1, 1), (1, 1), (-1, -1), (1, -1) })
            {
                float x = (sx < 0 ? PanelLeft + Inset : PanelRight - Inset), y = (sy < 0 ? PanelBottom + Inset : PanelTop - Inset);
                Bar(menu.transform, new Vector3(x - sx * Arm / 2f, y, z - 0.01f), new Vector2(Arm, Thick), bg);
                Bar(menu.transform, new Vector3(x, y - sy * Arm / 2f, z - 0.01f), new Vector2(Thick, Arm), bg);
            }
            // 左のメニューと中身の間の光る仕切り
            Bar(menu.transform, new Vector3(-2.78f, cy - 0.1f, z - 0.01f), new Vector2(0.012f, h - 0.9f), bg, 0.35f);
        }
        catch (Exception ex) { Logger.Exception(ex, "ZeroSettingUI.Neon"); }
    }

    private static SpriteRenderer Piece(Transform parent, string name, Sprite sprite, Vector3 pos, SpriteRenderer like)
    {
        var obj = new GameObject(name);
        obj.layer = parent.gameObject.layer;
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = pos;
        var sr = obj.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerID = like.sortingLayerID;
        sr.sortingOrder = like.sortingOrder;
        return sr;
    }

    private static void Bar(Transform parent, Vector3 pos, Vector2 size, SpriteRenderer like, float alpha = 0.85f)
    {
        var sr = Piece(parent, "ZeroNeonBar", lineSprite, pos, like);
        sr.transform.localScale = new Vector3(size.x, size.y, 1f);
        sr.color = new Color(NeonCyan.r, NeonCyan.g, NeonCyan.b, alpha);
    }

    /// <summary>毎フレーム: 走査線を流す・格子をゆっくり明滅させる・検索の文字を打つ</summary>
    [HarmonyLib.HarmonyPatch(typeof(ModManager), nameof(ModManager.LateUpdate))]
    private static class NeonAnimatePatch
    {
        public static void Postfix()
        {
            try
            {
                if (scanLine == null || !scanLine.gameObject.activeInHierarchy) return;
                float t = Time.time;
                float p = (t % 4.5f) / 4.5f; // 4.5 秒で上から下へ
                var pos = scanLine.localPosition;
                scanLine.localPosition = new Vector3(pos.x, PanelTop - 0.45f - (PanelTop - PanelBottom - 0.9f) * p, pos.z); // 帯がパネルの外にはみ出ないように
                if (gridRenderer != null)
                    gridRenderer.color = new Color(1f, 1f, 1f, 0.75f + 0.25f * (float)Math.Sin(t * 1.3f));
                UpdateSearch();
                SyncPlates();
            }
            catch (Exception ex) { Logger.Exception(ex, "ZeroSettingUI.Neon"); }
        }
    }
}
