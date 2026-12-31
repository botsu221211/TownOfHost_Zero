using System.Collections.Generic;
using System.Linq;
using System.Text;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Templates;
using UnityEngine;

namespace TownOfHostZero;

/// <summary>
/// 役職の一覧・MODの設定の検索 (TOH_Zero)。「検索」の箱を押してから文字を打つと、名前・読みに合う役職だけを出す
/// Enter で打ち終わり (絞り込みはそのまま)、Esc で検索を消す。タブを変えると消える
/// </summary>
public static partial class ZeroSettingUI
{
    private static string searchQuery = "";
    private static bool searchFocused;
    private static SimpleButton searchButton;
    private const int SearchMaxLength = 12;

    private static bool Searching => searchQuery.Length > 0;

    private static void OnSearchClicked()
    {
        SetSearchFocus(!searchFocused);
        DrawSearchLabel();
    }

    private static void ClearSearch()
    {
        searchQuery = "";
        SetSearchFocus(false);
    }

    /// <summary>検索の箱を押している間だけ、日本語入力 (IME) を使えるようにする</summary>
    private static void SetSearchFocus(bool on)
    {
        searchFocused = on;
        try { Input.imeCompositionMode = on ? IMECompositionMode.On : IMECompositionMode.Auto; }
        catch (System.Exception ex) { Logger.Swallowed(ex); }
        composing = false;
    }
    /// <summary>前のフレームで日本語の変換中だったか (変換を決める Enter で検索を閉じないように)</summary>
    private static bool composing;

    /// <summary>カタカナをひらがなに・英字を小文字にそろえる (「ジャッカル」でも「じゃっかる」でも合うように)</summary>
    private static string NormalizeForSearch(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in Modules.ChatInput.ToHalfWidth(s).ToLowerInvariant())
            sb.Append(c is >= 'ァ' and <= 'ヶ' ? (char)(c - 0x60) : c);
        return sb.ToString();
    }

    private static bool MatchesSearch(CustomRoles role)
    {
        string q = NormalizeForSearch(searchQuery);
        return NormalizeForSearch(Utils.GetRoleName(role)).Contains(q)
            || NormalizeForSearch(RoleTableUI.ReadingOf(role)).Contains(q)
            || role.ToString().ToLowerInvariant().Contains(q);
    }

    private static bool NameMatches(OptionItem option)
        => NormalizeForSearch(option.GetName().RemoveHtmlTags()).Contains(NormalizeForSearch(searchQuery));
    private static bool SubtreeMatches(OptionItem option) => NameMatches(option) || option.Children.Any(SubtreeMatches);

    /// <summary>MODの設定: 名前に合う設定と、その親・中の設定だけを残す。見出しの名前が合えば、その見出しの中は全部残す</summary>
    private static void KeepOnlyMatched()
    {
        var kept = new List<Entry>();
        Entry pendingHeader = null;
        bool headerMatches = false;
        foreach (var e in entries)
        {
            if (e.Kind == EntryKind.Header)
            {
                if (e.Depth > 0) continue;
                pendingHeader = e;
                headerMatches = e.Option is TextOptionItem ? NameMatches(e.Option)
                    : NormalizeForSearch(e.Option.IsHeaderName ?? "").Contains(NormalizeForSearch(searchQuery));
                continue;
            }
            bool match = headerMatches || SubtreeMatches(e.Option);
            for (var p = e.Option.Parent; !match && p != null; p = p.Parent) match = NameMatches(p);
            if (!match) continue;
            if (pendingHeader != null) kept.Add(pendingHeader);
            pendingHeader = null;
            kept.Add(e);
        }
        entries.Clear();
        entries.AddRange(kept);
    }

    private static void DrawSearchLabel()
    {
        if (searchButton == null) return;
        bool caret = searchFocused && Time.time % 1f < 0.55f;
        string compo = searchFocused ? Input.compositionString : "";
        searchButton.Label.text = searchFocused
            ? $"<color=#5ff2ff>{(Searching ? searchQuery : "")}<u>{compo}</u>{(caret ? "|" : " ")}</color>"
            : Searching ? $"<color=#ffd84d>検索：{searchQuery}</color>" : "<color=#8ccfff>検索…</color>";
        searchButton.NormalSprite.color = searchFocused || Searching ? SelectedColor : ButtonColor;
    }

    /// <summary>毎フレーム: 検索の箱を押している間、打った文字を読む</summary>
    private static void UpdateSearch()
    {
        if (searchButton == null || !searchFocused) return;
        if (!searchButton.Button.gameObject.activeInHierarchy)
        {
            SetSearchFocus(false);
            return;
        }
        string before = searchQuery;
        // 日本語の変換中 (と、変換を決めたフレーム) の Enter・Esc・BackSpace は日本語入力のものなので、検索では使わない
        bool imeBusy = composing || !string.IsNullOrEmpty(Input.compositionString);
        composing = !string.IsNullOrEmpty(Input.compositionString);
        if (!imeBusy && Input.GetKeyDown(KeyCode.Escape)) ClearSearch();
        else if (!imeBusy && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))) SetSearchFocus(false);
        else
        {
            foreach (var c in Input.inputString)
            {
                if (c == '\b') { if (!imeBusy && searchQuery.Length > 0) searchQuery = searchQuery[..^1]; }
                else if (!char.IsControl(c) && searchQuery.Length < SearchMaxLength) searchQuery += c;
            }
        }
        if (searchQuery != before) Rebuild(true);
        else DrawSearchLabel();
    }
}
