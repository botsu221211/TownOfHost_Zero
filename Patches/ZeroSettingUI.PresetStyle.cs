using System;
using System.Collections.Generic;
using TownOfHostZero.Templates;
using UnityEngine;

namespace TownOfHostZero;

/// <summary>
/// プリセット画面の見た目 (TOH_Zero)。ボタンの後ろに「板」(角の丸い四角) を敷いて、何が押せるか・どれを選んでいるかを見せる
///   プリセット 1〜5 … 1 本の帯の中の切り替え (選んでいるものだけ水色に光る)
///   見方の切り替え … 下の大きな枠につながるタブ (選んでいるタブは枠と同じ色で、金の下線)
///   カード       … 枠の中の四角いボタン (選んでいるものは水色の縁と左の印)
/// </summary>
public static partial class ZeroSettingUI
{
    private sealed class Plate
    {
        public SpriteRenderer Fill, Border, Accent;
        public Color F = Color.clear, B = Color.clear, A = Color.clear;
        public bool Hover;
        /// <summary>元のボタンの色に合わせて塗る板 (色が変わったら毎フレーム塗り直す)</summary>
        public SpriteRenderer Source;
        public Color LastSource;
        public void Apply()
        {
            if (Fill == null) return;
            Fill.color = Hover ? Color.Lerp(F, new Color(0.45f, 0.9f, 1f, Mathf.Max(F.a, 0.5f)), 0.22f) : F;
            Border.color = Hover && B.a < 0.6f ? new Color(B.r, B.g, B.b, 0.7f) : B;
            if (Accent != null) Accent.color = A;
        }
    }
    private static readonly Dictionary<int, Plate> plates = new();
    private const float PlateLine = 0.022f;

    private static SpriteRenderer PlatePiece(Transform parent, string name, Vector3 pos, Vector2 size)
    {
        var obj = new GameObject(name);
        obj.layer = parent.gameObject.layer;
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = pos;
        var sr = obj.AddComponent<SpriteRenderer>();
        sr.sprite = RoundSprite();
        sr.drawMode = SpriteDrawMode.Sliced;
        sr.size = size;
        sr.color = Color.clear;
        return sr;
    }

    /// <summary>ボタンの後ろに板を敷く (ボタンの元の絵は使わない)。accent: 下の線 (タブ) か左の印 (カード)</summary>
    private static Plate AddPlate(PassiveButton button, Vector2 size, int accent = 0)
    {
        if (button == null) return null;
        var id = button.GetInstanceID();
        if (plates.TryGetValue(id, out var old)) return old;
        var root = new GameObject("ZeroPlate");
        root.layer = button.gameObject.layer;
        root.transform.SetParent(button.transform, false);
        root.transform.localPosition = new Vector3(0f, 0f, 0.3f);
        var p = new Plate
        {
            Border = PlatePiece(root.transform, "Border", Vector3.zero, size),
            Fill = PlatePiece(root.transform, "Fill", new Vector3(0f, 0f, -0.01f), size - new Vector2(PlateLine * 2f, PlateLine * 2f)),
        };
        if (accent == 1) p.Accent = PlatePiece(root.transform, "Underline", new Vector3(0f, -size.y / 2f + 0.03f, -0.02f), new Vector2(size.x - 0.24f, 0.04f));
        if (accent == 2) p.Accent = PlatePiece(root.transform, "Mark", new Vector3(-size.x / 2f + 0.07f, 0f, -0.02f), new Vector2(0.05f, size.y - 0.2f));
        foreach (var obj in new[] { button.inactiveSprites, button.activeSprites })
        {
            var sr = obj == null ? null : obj.GetComponent<SpriteRenderer>();
            if (sr != null) sr.enabled = false;
        }
        button.OnMouseOver ??= new();
        button.OnMouseOut ??= new();
        button.OnMouseOver.AddListener((Action)(() => { p.Hover = true; p.Apply(); }));
        button.OnMouseOut.AddListener((Action)(() => { p.Hover = false; p.Apply(); }));
        plates[id] = p;
        return p;
    }
    private static Plate AddPlate(SimpleButton b, int accent = 0) => SimpleButton.IsNullOrDestroyed(b) ? null : AddPlate(b.Button, b.Scale, accent);

    private static void Paint(SimpleButton b, Color fill, Color border, Color? accent = null)
    {
        if (SimpleButton.IsNullOrDestroyed(b) || !plates.TryGetValue(b.Button.GetInstanceID(), out var p)) return;
        p.F = fill;
        p.B = border;
        p.A = accent ?? Color.clear;
        p.Apply();
    }

    /// <summary>まだ板の無いボタン全部に、元の色に合わせた板を敷く (陣営ごと・共有などのボタン)</summary>
    private static void PlateRest(GameObject root)
    {
        foreach (var pb in root.GetComponentsInChildren<PassiveButton>(true))
        {
            if (plates.ContainsKey(pb.GetInstanceID()) || !pb.enabled) continue;
            var col = pb.GetComponent<BoxCollider2D>();
            if (col == null || !col.enabled) continue;
            var src = pb.inactiveSprites == null ? null : pb.inactiveSprites.GetComponent<SpriteRenderer>();
            var p = AddPlate(pb, col.size);
            if (p == null) continue;
            p.Source = src;
            SyncPlate(p, true);
        }
    }
    private static void SyncPlate(Plate p, bool force)
    {
        if (p.Source == null) return;
        var c = p.Source.color;
        if (!force && c == p.LastSource) return;
        p.LastSource = c;
        p.F = new Color(c.r * 0.35f, c.g * 0.35f, c.b * 0.45f + 0.04f, 0.9f);
        p.B = new Color(c.r, c.g, c.b, 0.75f);
        p.Apply();
    }
    /// <summary>毎フレーム: 元のボタンの色が変わった板を塗り直す</summary>
    private static void SyncPlates()
    {
        if (presetPanel == null || !presetPanel.activeInHierarchy) return;
        foreach (var p in plates.Values)
            if (p.Source != null) SyncPlate(p, false);
    }

    // ───── 色 ─────
    private static readonly Color PlateIdleFill = new(0.07f, 0.14f, 0.27f, 0.9f);
    private static readonly Color PlateIdleBorder = new(0.35f, 0.8f, 1f, 0.32f);
    private static readonly Color PlateOnFill = new(0.1f, 0.34f, 0.52f, 0.95f);
    private static readonly Color PlateOnBorder = new(0.4f, 0.95f, 1f, 1f);
    private static readonly Color PlateCyan = new(0.36f, 0.94f, 1f, 1f);
    private static readonly Color PlateGold = new(1f, 0.85f, 0.3f, 1f);
    private static readonly Color PlateDangerFill = new(0.26f, 0.06f, 0.09f, 0.9f);
    private static readonly Color PlateDangerOnFill = new(0.46f, 0.1f, 0.13f, 0.95f);
    private static readonly Color PlateDangerBorder = new(1f, 0.45f, 0.45f, 0.6f);
    private static readonly Color PlateDangerOnBorder = new(1f, 0.55f, 0.55f, 1f);

    private static void PaintSlot(SimpleButton b, bool current) =>
        Paint(b, current ? new Color(0.36f, 0.94f, 1f, 0.92f) : new Color(0f, 0f, 0f, 0f), current ? PlateCyan : Color.clear);
    private static void PaintTab(SimpleButton b, bool current) =>
        Paint(b, current ? new Color(0.06f, 0.17f, 0.32f, 0.97f) : new Color(0.04f, 0.08f, 0.16f, 0.6f),
            current ? PlateOnBorder : new Color(0.35f, 0.8f, 1f, 0.15f), current ? PlateGold : null);
    private static void PaintCard(SimpleButton b, bool selected, bool danger) =>
        Paint(b, danger ? (selected ? PlateDangerOnFill : PlateDangerFill) : selected ? PlateOnFill : PlateIdleFill,
            danger ? (selected ? PlateDangerOnBorder : PlateDangerBorder) : selected ? PlateOnBorder : PlateIdleBorder,
            selected ? (danger ? PlateDangerOnBorder : PlateCyan) : null);
    private static void PaintRun(SimpleButton b, bool danger) =>
        Paint(b, danger ? new Color(0.55f, 0.12f, 0.15f, 0.95f) : new Color(0.08f, 0.42f, 0.66f, 0.95f), danger ? PlateDangerOnBorder : PlateOnBorder);

    private static void ClearPlates() => plates.Clear();
}
