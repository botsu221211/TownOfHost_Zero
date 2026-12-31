using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TownOfHostZero;

/// <summary>
/// MOD 設定の欄(見出しごと)を、見出しを押して畳む/開く (TOH_Zero)。
/// 起動した時は全部畳んである。開いた欄は、Among Us を閉じるまで開いたまま
/// </summary>
public static class SettingSectionFold
{
    /// <summary>開いている欄(見出しの設定の番号)。ここに無い欄は畳んである</summary>
    private static readonly HashSet<int> opened = new();
    /// <summary>見出しの元の文字(▼/▶ を付ける前)</summary>
    private static readonly Dictionary<int, string> baseTitles = new();

    /// <summary>畳めるタブか(役職の表のタブは別の表示なので除く)</summary>
    public static bool IsFoldableTab(TabGroup tab) => !RoleTableUI.IsTableTab(tab);

    /// <summary>この見出しの欄が畳まれているか</summary>
    public static bool IsCollapsed(OptionItem header, TabGroup tab)
        => IsFoldableTab(tab) && !opened.Contains(header.Id);

    /// <summary>見出しを作った時に呼ぶ。▼/▶ を付けて、押すと畳む/開くようにする</summary>
    public static void Register(int index, OptionItem header, CategoryHeaderMasked label, GameOptionsMenu menu, TabGroup tab)
    {
        if (!IsFoldableTab(tab) || label == null) return;
        baseTitles[index] = label.Title.text;
        UpdateTitle(index, header, label, tab);

        var go = label.gameObject;
        var collider = go.GetComponent<BoxCollider2D>() ?? go.AddComponent<BoxCollider2D>();
        collider.size = new Vector2(11f, 0.8f);
        collider.offset = new Vector2(3.5f, -0.1f);
        var button = go.GetComponent<PassiveButton>() ?? go.AddComponent<PassiveButton>();
        button.OnClick = new();
        button.OnMouseOver = new();
        button.OnMouseOut = new();
        button.ClickMask = menu.ButtonClickMask;
        var id = header.Id;
        button.OnClick.AddListener((Action)(() =>
        {
            if (!opened.Add(id)) opened.Remove(id);
            UpdateTitle(index, header, label, tab);
            GameOptionsMenuPatch.RefreshSettings(menu, tab);
        }));
    }

    /// <summary>見出しの ▼(開いている)/▶(畳んでいる)を付け直す</summary>
    public static void UpdateTitle(int index, OptionItem header, CategoryHeaderMasked label, TabGroup tab)
    {
        if (!IsFoldableTab(tab) || label == null || !baseTitles.TryGetValue(index, out var title)) return;
        label.Title.text = $"{(IsCollapsed(header, tab) ? "▶" : "▼")} {title}";
    }
}
