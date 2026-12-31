using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using TownOfHostZero.Modules;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Templates;
using UnityEngine;

namespace TownOfHostZero;

/// <summary>
/// TOH_Zero だけの設定の便利機能
///   プリセット画面「共有・コピー」… 設定の共有コード (コピー/読み込み)・プリセットを丸ごと別のプリセットに写す
///   お気に入り (★) … 役職の行の ★ を押すと覚える (TOHZ_DATA/Favorites.txt)。並び替えの「★が上」で上に集まる
/// </summary>
public static partial class ZeroSettingUI
{
    /******** 共有・コピーの画面 (プリセット画面の 5 つ目の見方) ********/
    private static GameObject shareRoot;
    private static SimpleButton shareCopyButton, shareLoadButton;
    private static readonly List<(int slot, SimpleButton button)> copyButtons = new();
    private static TextMeshPro copyCaption;

    private static void CreateShareView()
    {
        shareRoot = NewRoot("PresetShare");
        var parent = shareRoot.transform;

        // 「共有コード」と「プリセットのコピー」を、それぞれ枠で囲む
        Frame(parent, "ShareFrame", new Vector3(0f, -0.05f, 0f), new Vector2(6.5f, 1.55f), FrameFill, FrameBorder);
        Frame(parent, "CopyFrame", new Vector3(0f, -1.62f, 0f), new Vector2(6.5f, 1.3f), FrameFill, FrameBorder);
        var t1 = TMPTemplate.Create("ShareTitle", "<b>設定の共有コード</b>", new Color(0.62f, 0.86f, 1f), 2.0f, TextAlignmentOptions.Left, true, parent);
        t1.rectTransform.sizeDelta = new Vector2(6f, 0.35f);
        t1.transform.localPosition = new Vector3(0f, 0.5f, 0f);
        var d1 = TMPTemplate.Create("ShareDesc",
            "今のプリセットの設定を文字にしてコピーします。Discord などに貼って、ほかのホストが「読み込む」と同じ設定になります。",
            Color.white, 1.5f, TextAlignmentOptions.TopLeft, true, parent);
        d1.enableWordWrapping = true;
        d1.rectTransform.sizeDelta = new Vector2(6f, 0.6f);
        d1.transform.localPosition = new Vector3(0f, 0.0f, 0f);
        shareCopyButton = new SimpleButton(parent, "ShareCopy", new Vector3(-1.5f, -0.55f, 0f), ButtonColor, ButtonHoverColor, (Action)OnShareCopy, "コードをコピー");
        shareLoadButton = new SimpleButton(parent, "ShareLoad", new Vector3(1.5f, -0.55f, 0f), ButtonColor, ButtonHoverColor, (Action)OnShareLoad, "コピーしたコードを読み込む");
        foreach (var b in new[] { shareCopyButton, shareLoadButton })
        {
            b.Scale = new Vector2(2.8f, 0.46f);
            b.FontSize = 1.9f;
        }

        var t2 = TMPTemplate.Create("CopyTitle", "<b>プリセットのコピー</b>", new Color(0.62f, 0.86f, 1f), 2.0f, TextAlignmentOptions.Left, true, parent);
        t2.rectTransform.sizeDelta = new Vector2(6f, 0.35f);
        t2.transform.localPosition = new Vector3(0f, -1.2f, 0f);
        copyCaption = TMPTemplate.Create("CopyCaption", "", Color.white, 1.5f, TextAlignmentOptions.Left, true, parent);
        copyCaption.rectTransform.sizeDelta = new Vector2(6f, 0.3f);
        copyCaption.transform.localPosition = new Vector3(0f, -1.55f, 0f);
        for (int i = 0; i < OptionItem.NumPresets - 1; i++)
        {
            int k = i;
            var b = new SimpleButton(parent, $"CopyTo{i}", new Vector3(-2.25f + 1.5f * i, -2.0f, 0f), ButtonColor, ButtonHoverColor, (Action)(() => OnCopyClicked(k)), "");
            b.Scale = new Vector2(1.44f, 0.44f);
            b.FontSize = 1.7f;
            b.Label.enableWordWrapping = false;
            b.Label.overflowMode = TextOverflowModes.Ellipsis;
            b.Label.rectTransform.sizeDelta = new Vector2(1.36f, 0.42f);
            copyButtons.Add((-1, b));
        }
    }

    /// <summary>コピー先のボタン: 今のプリセット以外の 4 つ</summary>
    private static void UpdateShareView()
    {
        if (shareRoot == null) return;
        copyCaption.text = $"今のプリセット「{PresetName(OptionItem.CurrentPreset)}」を、下のプリセットに丸ごと写します <color=#ff8080>(写した先の設定は消えます)</color>";
        int k = 0;
        for (int slot = 0; slot < OptionItem.NumPresets; slot++)
        {
            if (slot == OptionItem.CurrentPreset) continue;
            var b = copyButtons[k].button;
            copyButtons[k] = (slot, b);
            b.Label.text = $"→ {PresetName(slot)}";
            k++;
        }
        shareCopyButton.Label.text = "コードをコピー";
        shareLoadButton.Label.text = "コピーしたコードを読み込む";
    }

    private static void OnShareCopy()
    {
        OptionSerializer.SaveToClipboard();
        Logger.Info($"設定の共有コードをコピー (プリセット {OptionItem.CurrentPreset + 1})", "ZeroSettingUI");
        UpdateShareView();
        shareCopyButton.Label.text = "<color=#7dffa8>コピーしました！</color>";
    }

    private static void OnShareLoad()
    {
        if (!ConfirmTwice("shareLoad"))
        {
            UpdateShareView();
            shareLoadButton.Label.text = "<color=#ffd84d>もう一度押すと読み込む</color>";
            return;
        }
        // 読み込む前の設定は「元に戻す」で戻せる (MOD の設定だけ。本編のゲーム設定は戻らない)
        RecordUndo("共有コードの読み込み");
        OptionSerializer.LoadFromClipboard();
        OptionSaver.Save();
        GameOptionsMenuPatch.RefreshChildSettings();
        UpdatePresetPanel();
        shareLoadButton.Label.text = "<color=#7dffa8>読み込みました (失敗した時はチャットに出ます)</color>";
    }

    private static void OnCopyClicked(int k)
    {
        var (slot, button) = copyButtons[k];
        if (slot < 0) return;
        if (!ConfirmTwice($"copy{slot}"))
        {
            UpdateShareView();
            button.Label.text = "<color=#ffd84d>もう一度で上書き</color>";
            return;
        }
        int from = OptionItem.CurrentPreset, count = 0;
        foreach (var option in OptionItem.AllOptions)
        {
            if (option.IsSingleValue || option is PresetOptionItem) continue;
            option.AllValues[slot] = option.AllValues[from];
            count++;
        }
        OptionSaver.Save();
        Logger.Info($"プリセット {from + 1} を プリセット {slot + 1} にコピー ({count}件)", "ZeroSettingUI");
        UpdateShareView();
        button.Label.text = "<color=#7dffa8>コピーしました！</color>";
    }

    /******** お気に入り (★) ********/
    private const string FavoritesPath = "./TOHZ_DATA/Favorites.txt";
    private static HashSet<CustomRoles> favorites;

    private static HashSet<CustomRoles> Favorites
    {
        get
        {
            if (favorites != null) return favorites;
            favorites = new();
            try
            {
                if (File.Exists(FavoritesPath))
                    foreach (var line in File.ReadAllLines(FavoritesPath))
                        if (Enum.TryParse<CustomRoles>(line.Trim(), out var role)) favorites.Add(role);
                Logger.Info($"お気に入りを読み込み ({favorites.Count}件)", "ZeroSettingUI");
            }
            catch (Exception ex) { Logger.Exception(ex, "ZeroSettingUI.Favorites"); }
            return favorites;
        }
    }

    public static bool IsFavorite(CustomRoles role) => Favorites.Contains(role);

    private static void ToggleFavorite(CustomRoles role)
    {
        if (!Favorites.Add(role)) Favorites.Remove(role);
        try
        {
            Directory.CreateDirectory("./TOHZ_DATA");
            File.WriteAllLines(FavoritesPath, Favorites.Select(r => r.ToString()));
            Logger.Info($"お気に入りを保存 ({Favorites.Count}件)", "ZeroSettingUI");
        }
        catch (Exception ex) { Logger.Exception(ex, "ZeroSettingUI.Favorites"); }
    }

    private static void ClearShareView()
    {
        shareRoot = null;
        shareCopyButton = shareLoadButton = null;
        copyButtons.Clear();
        copyCaption = null;
    }
}
