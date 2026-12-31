using System;
using TMPro;
using UnityEngine;
using Mathf = TownOfHostZero.Modules.FastMath; // Unity の Mathf は遅いので (FastMath)

namespace TownOfHostZero.Modules;

/// <summary>
/// 役職の発表の演出で使う、絵・文字・音の道具 (TOH_Zero)。執行官・戦車・ノックアウター・ゼウスなどの演出から使う。
/// </summary>
public static class IntroParts
{
    internal static void PlayClink(float volume)
    {
        // 守護天使のガードの「カキン」(無ければキルの音)
        var clip = RoleManager.Instance != null && RoleManager.Instance.protectAnim != null ? RoleManager.Instance.protectAnim.UseSound : null;
        if (clip == null && PlayerControl.LocalPlayer != null) clip = PlayerControl.LocalPlayer.KillSfx;
        if (clip != null) SoundManager.Instance.PlaySound(clip, false, volume);
    }

    internal static float Ease(float x)
    {
        x = Mathf.Clamp01(x);
        return 1f - (1f - x) * (1f - x);
    }

    /******** 絵を作る ********/
    /// <summary>大きさ w × h の板を置く (絵の大きさによらない)</summary>
    internal static SpriteRenderer Quad(GameObject parent, string name, Texture2D tex, float x, float y, float z, float w, float h, int layer)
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

    internal static void PlaceAt(TextMeshPro tmp, Transform space, float x, float y, float z)
    {
        var t = tmp.transform;
        t.localPosition = new Vector3(x, y, z);
        tmp.ForceMeshUpdate();
        var c = space.InverseTransformPoint(t.TransformPoint(tmp.textBounds.center));
        t.localPosition = new Vector3(x - (c.x - x), y - (c.y - y), z);
    }

    internal static TextMeshPro CloneText(TextMeshPro src, GameObject parent, string name, int layer)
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
    internal static Texture2D Tex(int w, int h, Func<float, float, float> alpha)
    {
        // 1 点ずつ SetPixel するとゲーム本体への呼び出しが点の数だけ起きて、大きな絵だと数秒かかる。まとめて 1 回で渡す
        // Unity の Color・Mathf も 1 回ごとにゲーム本体を通るので、点の計算は C# だけで行い、バイトの列で渡す
        return Raw(w, h, (x, y) => (1f, 1f, 1f, alpha((x + 0.5f) / w - 0.5f, (y + 0.5f) / h - 0.5f)));
    }

    /// <summary>色付きの絵。pixel(x, y) は画素の番号 (左下が 0,0) で、(r, g, b, a) を返す</summary>
    internal static Texture2D Raw(int w, int h, Func<int, int, (float r, float g, float b, float a)> pixel)
    {
        var data = new byte[w * h * 4]; // ARGB32: A R G B の順
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var (r, g, b, a) = pixel(x, y);
                var i = (y * w + x) * 4;
                data[i] = B(a); data[i + 1] = B(r); data[i + 2] = B(g); data[i + 3] = B(b);
            }
        var tex = NewTexture(w, h);
        tex.LoadRawTextureData((Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>)data);
        tex.Apply();
        return tex;
    }
    private static byte B(float v) => (byte)(Mathf.Clamp01(v) * 255f + 0.5f);
    internal static Texture2D Solid() => Tex(4, 4, (_, _) => 1f);
}
