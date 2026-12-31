using System;

namespace TownOfHostZero.Modules;

/// <summary>
/// UnityEngine.Mathf と同じ使い方の計算 (TOH_Zero)。
/// MOD から Unity の Mathf を呼ぶと 1 回ごとにゲーム本体を通るので遅い (発表の演出の絵を作るのに数秒かかっていた)。
/// 発表の演出のファイルの先頭で `using Mathf = TownOfHostZero.Modules.FastMath;` として使う
/// </summary>
public static class FastMath
{
    public const float PI = MathF.PI, Deg2Rad = MathF.PI / 180f, Rad2Deg = 180f / MathF.PI;

    public static float Abs(float v) => MathF.Abs(v);
    public static float Sqrt(float v) => MathF.Sqrt(v);
    public static float Sin(float v) => MathF.Sin(v);
    public static float Cos(float v) => MathF.Cos(v);
    public static float Exp(float v) => MathF.Exp(v);
    public static float Pow(float a, float b) => MathF.Pow(a, b);
    public static float Atan2(float y, float x) => MathF.Atan2(y, x);
    public static float Floor(float v) => MathF.Floor(v);
    public static float Round(float v) => MathF.Round(v);
    public static int RoundToInt(float v) => (int)MathF.Round(v);
    public static int CeilToInt(float v) => (int)MathF.Ceiling(v);
    public static float Max(float a, float b) => a > b ? a : b;
    public static float Min(float a, float b) => a < b ? a : b;
    public static int Max(int a, int b) => a > b ? a : b;
    public static int Min(int a, int b) => a < b ? a : b;
    public static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;
    public static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;
    public static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
    public static float Repeat(float t, float length) => Clamp(t - MathF.Floor(t / length) * length, 0f, length);
    public static float DeltaAngle(float current, float target)
    {
        var d = Repeat(target - current, 360f);
        return d > 180f ? d - 360f : d;
    }

    /// <summary>なめらかなノイズ (0〜1 くらい)。Unity の PerlinNoise と同じ使い方 (値は同じではない)</summary>
    public static float PerlinNoise(float x, float y)
    {
        int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y);
        float xf = x - xi, yf = y - yi;
        float u = Fade(xf), v = Fade(yf);
        var a = Mix(Grad(Hash(xi, yi), xf, yf), Grad(Hash(xi + 1, yi), xf - 1f, yf), u);
        var b = Mix(Grad(Hash(xi, yi + 1), xf, yf - 1f), Grad(Hash(xi + 1, yi + 1), xf - 1f, yf - 1f), u);
        return Clamp01(Mix(a, b, v) * 0.7f + 0.5f);
    }
    private static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);
    private static float Mix(float a, float b, float t) => a + (b - a) * t;
    private static int Hash(int x, int y)
    {
        var h = (uint)(x * 374761393 + y * 668265263);
        h = (h ^ (h >> 13)) * 1274126177u;
        return (int)((h ^ (h >> 16)) & 7);
    }
    private static float Grad(int h, float x, float y) => h switch
    {
        0 => x + y, 1 => -x + y, 2 => x - y, 3 => -x - y,
        4 => x, 5 => -x, 6 => y, _ => -y,
    };
}
