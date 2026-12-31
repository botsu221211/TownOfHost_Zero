using UnityEngine;

namespace TownOfHostZero;

/// <summary>
/// 設定画面の「枠」(TOH_Zero)。文字だけが並ぶ所を、角の丸い四角で囲んでまとまりを見せる。
/// 縁の色の四角の上に、少し小さい中の色の四角を重ねる。文字やボタンより奥 (z が大きい) に置く
/// </summary>
public static partial class ZeroSettingUI
{
    private static readonly Color FrameFill = new(0.03f, 0.07f, 0.14f, 0.88f);
    private static readonly Color FrameBorder = new(0.3f, 0.85f, 1f, 0.9f);
    private static readonly Color FrameRowFill = new(0.05f, 0.11f, 0.2f, 0.9f);
    private static readonly Color FrameRowAltFill = new(0.03f, 0.07f, 0.14f, 0.9f);
    private const float FrameLine = 0.025f;

    /// <summary>center を真ん中に size の枠を作る。border を null にすると縁なし</summary>
    private static GameObject Frame(Transform parent, string name, Vector3 center, Vector2 size, Color fill, Color? border = null)
    {
        var root = new GameObject(name);
        root.layer = parent.gameObject.layer;
        root.transform.SetParent(parent, false);
        root.transform.localPosition = new Vector3(center.x, center.y, center.z + 0.5f);
        if (border is Color b) FramePiece(root.transform, "Border", size, b, 0.01f);
        FramePiece(root.transform, "Fill", border == null ? size : size - new Vector2(FrameLine * 2f, FrameLine * 2f), fill, 0f);
        return root;
    }

    private static void FramePiece(Transform parent, string name, Vector2 size, Color color, float z)
    {
        var obj = new GameObject(name);
        obj.layer = parent.gameObject.layer;
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = new Vector3(0f, 0f, z);
        var sr = obj.AddComponent<SpriteRenderer>();
        sr.sprite = RoundSprite();
        sr.drawMode = SpriteDrawMode.Sliced;
        sr.size = size;
        sr.color = color;
    }
}
