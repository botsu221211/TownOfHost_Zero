using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace TownOfHostZero;

/// <summary>
/// 試合が始まる前の読み込み画面 (「他のプレイヤーを待っています」) を Zero の見た目にする (TOH_Zero・自分の画面だけ)
/// ・走っているクルー → ロケットの絵 / 黒い背景 → ホーム画面と同じ宇宙の絵 / 上に Zero のロゴ
/// </summary>
[HarmonyPatch(typeof(LoadingBarManager))]
public static class ZeroLoadingScreen
{
    // ％が変わるたびに呼ばれる (ToggleLoadingBar だけでは、試合の前の読み込み画面では呼ばれなかった)
    [HarmonyPatch(nameof(LoadingBarManager.SetLoadingPercent)), HarmonyPostfix]
    public static void SetLoadingPercentPostfix(LoadingBarManager __instance) => Postfix(__instance, true);

    private static bool logged;
    private static RectTransform rocket;
    private static float rocketScale = 1f;
    private static int movedLogoId;

    /// <summary>ロケットをゆらゆら揺らす (少し傾いて、上下にふわっと動く)</summary>
    [HarmonyPatch(typeof(ModManager), nameof(ModManager.LateUpdate)), HarmonyPostfix]
    public static void Wobble()
    {
        if (rocket == null || !rocket.gameObject.activeInHierarchy) return;
        var t = Time.time;
        rocket.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 2.2f) * 6f);
        rocket.anchoredPosition = new Vector2(0f, Mathf.Sin(t * 3.1f) * 5f / rocketScale); // 上下に 5 (画面の単位)
    }

    [HarmonyPatch(nameof(LoadingBarManager.ToggleLoadingBar)), HarmonyPostfix]
    public static void Postfix(LoadingBarManager __instance, bool on)
    {
        if (!on || __instance == null || __instance.loadingBar == null) return;
        try { Apply(__instance.loadingBar); }
        catch (System.Exception ex) { Logger.Swallowed(ex); }
    }

    private static void Apply(AmongUsLoadingBar bar)
    {
        // 作り: Loading Bar Manager > Loading Bar (これ) > Camera / Canvas > Logo・Bar (> Crewmate・Fill・Outline)
        var canvas = bar.GetComponentInChildren<Canvas>(true) ?? bar.GetComponentInParent<Canvas>();
        if (!logged)
        {
            logged = true;
            Logger.Info($"読み込み画面を差し替え (キャンバス: {(canvas != null ? canvas.name : "なし")})", "ZeroLoading");
            if (bar.crewmate != null)
                foreach (var c in bar.crewmate.GetComponentsInChildren<Component>(true))
                    Logger.Info($"  Crewmate の部品: {c.name} {c.GetIl2CppType().Name}", "ZeroLoading");
        }
        if (canvas == null) return;
        var root = canvas.transform;
        var rootRt = root.GetComponent<RectTransform>();
        if (rootRt == null) return;

        // クルー → ロケット
        if (bar.crewmate != null)
        {
            foreach (var anim in bar.crewmate.GetComponentsInChildren<Animator>(true)) anim.enabled = false;
            // クルーは SpriteRenderer で描かれていて、足した背景 (UI の絵) の後ろに隠れてしまう。
            // 元の絵は隠し、クルーの子に UI の絵でロケットを置く (クルーと一緒にゲージに沿って動く)
            foreach (var sr in bar.crewmate.GetComponentsInChildren<SpriteRenderer>(true)) sr.enabled = false;
            if (bar.crewmate.Find("ZeroLoadingRocket") == null)
            {
                var go = new GameObject("ZeroLoadingRocket");
                go.transform.SetParent(bar.crewmate, false);
                var img = go.AddComponent<Image>();
                img.sprite = ZeroSettingUI.LoadSprite("LoadingRocket.png", 100f);
                img.preserveAspect = true;
                img.raycastTarget = false;
                var rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                // クルーの部品は 60 倍に拡大されているので、その分小さくして元のクルーの 2 倍くらいにする
                var k = Mathf.Max(Mathf.Abs(bar.crewmate.localScale.y), 0.001f);
                rt.sizeDelta = new Vector2(140f / k, 140f / k);
                rocket = rt;
                rocketScale = k;
                rt.anchoredPosition = Vector2.zero;
                Logger.Info($"ロケットを置いた (クルーの大きさ {bar.crewmate.localScale})", "ZeroLoading");
            }
        }

        // 本体の「AMONG US」のロゴを少し上へ (1 回だけ)
        var amongUsLogo = root.Find("Logo");
        if (amongUsLogo != null && amongUsLogo.GetInstanceID() != movedLogoId)
        {
            movedLogoId = amongUsLogo.GetInstanceID();
            amongUsLogo.localPosition += new Vector3(0f, 25f, 0f);
        }

        // 背景とロゴは、読み込み画面のいちばん外側の部品の子にする (読み込み画面が消えると一緒に消える)
        var screen = root;
        var canvasRect = rootRt.rect;

        // 背景 (縦横の比を変えずに画面を埋める)
        var bgTf = screen.Find("ZeroLoadingBg");
        if (bgTf == null)
        {
            var go = new GameObject("ZeroLoadingBg");
            go.transform.SetParent(screen, false);
            var img = go.AddComponent<Image>();
            img.sprite = ZeroSettingUI.LoadSprite("HomeBackground.jpg", 100f);
            img.raycastTarget = false;
            bgTf = go.transform;
        }
        bgTf.SetAsFirstSibling();
        var bgRt = bgTf.GetComponent<RectTransform>();
        bgRt.anchorMin = bgRt.anchorMax = bgRt.pivot = new Vector2(0.5f, 0.5f);
        var scale = Mathf.Max(canvasRect.width / 1920f, canvasRect.height / 1080f);
        bgRt.sizeDelta = new Vector2(1920f * scale, 1080f * scale);
        bgTf.position = root.position;

        // 上に Zero のロゴ
        var logoTf = screen.Find("ZeroLoadingLogo");
        if (logoTf == null)
        {
            var go = new GameObject("ZeroLoadingLogo");
            go.transform.SetParent(screen, false);
            var img = go.AddComponent<Image>();
            img.sprite = ZeroSettingUI.LoadSprite("TownOfHostZero-Logo.png", 100f);
            img.preserveAspect = true;
            img.raycastTarget = false;
            logoTf = go.transform;
        }
        logoTf.SetAsLastSibling();
        var logoRt = logoTf.GetComponent<RectTransform>();
        logoRt.anchorMin = logoRt.anchorMax = logoRt.pivot = new Vector2(0.5f, 0.5f);
        logoRt.sizeDelta = new Vector2(canvasRect.width * 0.42f, canvasRect.width * 0.42f * 480f / 970f);
        logoTf.position = root.TransformPoint(new Vector3(0f, canvasRect.height * 0.5f - logoRt.sizeDelta.y * 0.6f - canvasRect.height * 0.08f, 0f));
    }

    /// <summary>読み込み画面の作りをログに出す (見た目がずれた時に直すため・1 回だけ)</summary>
    private static void LogTree(Transform t, int depth)
    {
        if (depth > 6) return;
        var img = t.GetComponent<Image>();
        var rt = t.GetComponent<RectTransform>();
        Logger.Info($"{new string(' ', depth * 2)}{t.name}{(img != null ? $" [Image:{img.sprite?.name} {img.color}]" : "")}{(rt != null ? $" {rt.rect.width:0}x{rt.rect.height:0}" : "")}", "ZeroLoading");
        for (int i = 0; i < t.childCount; i++) LogTree(t.GetChild(i), depth + 1);
    }
}
