using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using TownOfHostZero.Modules;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Templates;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TownOfHostZero;

/// <summary>
/// MOD の設定タブ (MODの設定・インポスター〜属性) の画面。本編の設定の行は使わず、全部ここで作る
///   役職のタブ … 1 行 1 役職: [オン/オフ] 役職名 [確率 ◀▶] [人数 ◀▶] [設定]。「設定」でその役職の細かい設定だけを出す
///   MODの設定 … 見出しごとに畳める。見出しを押すと開く/閉じる
/// 名前を押すと右の説明欄に説明が出る。ホイール・▲▼でスクロール、左 Shift を押しながら ◀▶ で 5 つずつ変わる
/// </summary>
public static partial class ZeroSettingUI
{
    // ==== レイアウト (GameSettingMenu 内の座標。左メニューの右端は -2.82、右の説明欄の左端はおよそ 3.3) ====
    private static readonly Vector3 OptionPanelPos = new(0.275f, 0f, -5f);
    private const float RowLeft = -2.9f, RowRight = 2.6f;
    private const float RowTopY = 1.48f, RowStep = 0.52f, RowHeight = 0.47f;
    private const int VisibleRowCount = 8;
    private const float ScrollX = 2.78f;
    // 行・ボタンの絵は縁が光る四角 (ZeroSettingUI.Neon.cs)。色は「縁の色」で、中は自動で暗くなる
    private static readonly Color32 RowColor = new(46, 92, 150, 150);
    private static readonly Color32 RowAltColor = new(38, 76, 128, 130);
    private static readonly Color32 HeaderColor = new(130, 100, 255, 230);
    private static readonly Color32 HeaderHoverColor = new(175, 150, 255, 255);
    private static readonly Color32 ValueBoxColor = new(70, 130, 190, 255);
    private static readonly Color32 ClearColor = new(0, 0, 0, 0);
    private static readonly Color32 NameHoverColor = new(120, 220, 255, 90);
    private static readonly Color32 OffColor = new(96, 108, 138, 255);
    private static readonly Color32 OffHoverColor = new(150, 162, 190, 255);

    private enum EntryKind { Header, Option, Role }
    private class Entry
    {
        public EntryKind Kind;
        public OptionItem Option;
        public CustomRoles Role;
        public int Depth;
        public int Count; // 見出し: 中の設定の数
    }
    private class RowUI
    {
        public GameObject Root;
        public SimpleButton Bg, Header, Pill, Star, Name, Toggle, Gear, Reset;
        public SimpleButton AMinus, APlus, ABox, BMinus, BPlus, BBox;
        public TextMeshPro AValue, BValue;
        public Entry Entry;
    }

    private static GameSettingMenu settingMenu;
    private static GameObject optionPanel;
    private static TabGroup? shownTab;
    /// <summary>「設定」で開いている役職 (null なら役職の一覧)</summary>
    private static CustomRoles? detailRole;
    private static bool onlyOn;
    /// <summary>役職の並び (押すたびに 標準 → あいうえお → 確率が高い順。確率が同じなら元の順)</summary>
    private enum RoleSort { Standard, Kana, Chance, Favorite }
    private static readonly string[] RoleSortNames = { "標準", "あいうえお", "確率が高い", "★が上" };
    /// <summary>あいうえお順の時に右に出す、行の頭へ飛ぶボタン</summary>
    private static readonly string[] KanaRows = { "あ", "か", "さ", "た", "な", "は", "ま", "や", "ら", "わ" };
    private static readonly List<SimpleButton> kanaButtons = new();
    private static RoleSort roleSort = RoleSort.Standard;
    /// <summary>初期値から変えた設定だけを出す (MODの設定・役職の細かい設定)</summary>
    private static bool onlyChanged;
    private static int scrollTop;
    private static readonly List<Entry> entries = new();
    private static readonly List<RowUI> rows = new();
    /// <summary>MODの設定で開いている見出し (設定の Id)。画面を閉じても覚えておく</summary>
    private static readonly HashSet<int> openedHeaders = new();
    private static readonly Dictionary<OptionItem, CustomRoles> spawnToRole = new();

    private static SpriteRenderer tabIcon;
    private static TextMeshPro tabTitle, tabCount, colChance, colCount, emptyText;
    private static SimpleButton backButton, onlyOnButton, foldAllButton, undoButton, sortButton, scrollUp, scrollDown, scrollTrack, scrollThumb;

    /******** 作る ********/
    public static void CreateOptionPanel(GameSettingMenu menu)
    {
        ClearOptionPanel();
        settingMenu = menu;
        optionPanel = new GameObject("ZeroOptionPanel");
        optionPanel.layer = menu.gameObject.layer;
        optionPanel.transform.SetParent(menu.transform, false);
        optionPanel.transform.localPosition = OptionPanelPos;
        var parent = optionPanel.transform;

        // 上: タブの絵と名前・右にボタン
        var iconObj = new GameObject("TabIcon");
        iconObj.layer = optionPanel.layer;
        iconObj.transform.SetParent(parent, false);
        iconObj.transform.localPosition = new Vector3(-2.65f, 2.17f, 0f);
        tabIcon = iconObj.AddComponent<SpriteRenderer>();

        tabTitle = Text(parent, "TabTitle", 3.2f, TextAlignmentOptions.Left, new Vector3(-1.37f, 2.17f, 0f), new Vector2(1.95f, 0.45f));
        tabTitle.fontStyle = FontStyles.Bold;
        tabTitle.enableAutoSizing = true;
        tabTitle.fontSizeMin = 1.8f;
        tabTitle.fontSizeMax = 3.2f;
        tabCount = Text(parent, "TabCount", 1.9f, TextAlignmentOptions.Center, new Vector3(2.6f, 2.17f, 0f), new Vector2(0.9f, 0.4f));

        backButton = Button(parent, "Back", new Vector3(-2.45f, 2.17f, 0f), new Vector2(1.0f, 0.44f), 1.9f, "◀ 戻る", () => { detailRole = null; Rebuild(true); });
        onlyOnButton = Button(parent, "Filter", new Vector3(0.35f, 2.17f, 0f), new Vector2(1.45f, 0.42f), 1.6f, "", OnFilterClicked);
        undoButton = Button(parent, "Undo", new Vector3(1.65f, 2.17f, 0f), new Vector2(1.0f, 0.42f), 1.7f, "元に戻す", Undo);
        foldAllButton = Button(parent, "FoldAll", new Vector3(2.6f, 2.17f, 0f), new Vector2(0.85f, 0.42f), 1.5f, "", () => SetAllHeaders(!AnyHeaderOpen()));

        // 列の名前 (役職の一覧だけ)
        var col = new Color(0.62f, 0.72f, 0.88f);
        searchButton = Button(parent, "Search", new Vector3(-2.15f, 1.83f, 0f), new Vector2(1.45f, 0.32f), 1.45f, "", OnSearchClicked);
        searchButton.Label.horizontalAlignment = HorizontalAlignmentOptions.Left;
        sortButton = Button(parent, "Sort", new Vector3(-0.6f, 1.83f, 0f), new Vector2(1.3f, 0.32f), 1.45f, "", () =>
        {
            roleSort = (RoleSort)(((int)roleSort + 1) % RoleSortNames.Length);
            Rebuild(true);
        });
        colChance = Text(parent, "ColChance", 1.6f, TextAlignmentOptions.Center, new Vector3(0.6f, 1.83f, 0f), new Vector2(1.1f, 0.3f), "出る確率");
        colCount = Text(parent, "ColCount", 1.6f, TextAlignmentOptions.Center, new Vector3(1.68f, 1.83f, 0f), new Vector2(0.9f, 0.3f), "人数");
        foreach (var t in new[] { colChance, colCount }) t.color = col;

        for (int i = 0; i < VisibleRowCount; i++) rows.Add(CreateRow(parent, i));

        emptyText = Text(parent, "Empty", 2.0f, TextAlignmentOptions.Center, new Vector3(-0.15f, 0.6f, 0f), new Vector2(5f, 1f), "");
        emptyText.color = col;

        // 右: スクロール
        scrollUp = Button(parent, "ScrollUp", new Vector3(ScrollX, RowTopY, 0f), new Vector2(0.28f, 0.4f), 1.5f, "▲", () => Scroll(-3));
        scrollDown = Button(parent, "ScrollDown", new Vector3(ScrollX, RowTopY - RowStep * (VisibleRowCount - 1), 0f), new Vector2(0.28f, 0.4f), 1.5f, "▼", () => Scroll(3));
        scrollTrack = Box(parent, "ScrollTrack", new Vector3(ScrollX, 0f, 0.05f), new Vector2(0.1f, 1f), ValueBoxColor);
        for (int k = 0; k < KanaRows.Length; k++)
        {
            int kk = k;
            float y = RowTopY - 0.33f - (RowStep * (VisibleRowCount - 1) - 0.66f) * k / (KanaRows.Length - 1);
            var kb = Button(parent, $"Kana{k}", new Vector3(ScrollX, y, 0f), new Vector2(0.3f, 0.27f), 1.35f, KanaRows[k], () => JumpToKana(kk));
            kanaButtons.Add(kb);
        }
        scrollThumb = Box(parent, "ScrollThumb", new Vector3(ScrollX, 0f, 0f), new Vector2(0.14f, 1f), new Color32(110, 150, 220, 255));

        FixRenderers(optionPanel);
        optionPanel.SetActive(false);
    }

    private static TextMeshPro Text(Transform parent, string name, float size, TextAlignmentOptions align, Vector3 pos, Vector2 box, string text = "")
    {
        var t = TMPTemplate.Create(name, text, Color.white, size, align, true, parent);
        t.enableWordWrapping = false;
        t.rectTransform.sizeDelta = box;
        t.transform.localPosition = pos;
        return t;
    }

    private static SimpleButton Button(Transform parent, string name, Vector3 pos, Vector2 size, float font, string label, Action onClick,
        Color32? color = null, Color32? hover = null)
    {
        var b = new SimpleButton(parent, name, pos, color ?? ButtonColor, hover ?? ButtonHoverColor, onClick, label);
        b.Scale = size;
        b.FontSize = font;
        b.Label.enableWordWrapping = false;
        b.Label.rectTransform.sizeDelta = new Vector2(Mathf.Max(0.1f, size.x - 0.08f), size.y);
        return b;
    }

    /// <summary>
    /// ボタンの四角が設定画面で見えるようにする (元のボタンの絵はマスクの外で消える設定・描く順が文字と違う)
    /// 文字と同じ描く順にそろえ、マスクを無視させる
    /// </summary>
    public static void FixRenderers(GameObject root)
    {
        // ボタンの絵を、角の丸い四角にする (元のボタンの絵は設定画面では出なかった)
        var round = NeonSprite();
        foreach (var pb in root.GetComponentsInChildren<PassiveButton>(true))
        {
            foreach (var obj in new[] { pb.inactiveSprites, pb.activeSprites })
            {
                var sr = obj == null ? null : obj.GetComponent<SpriteRenderer>();
                if (sr == null || round == null) continue;
                var size = sr.size;
                sr.sprite = round;
                sr.drawMode = SpriteDrawMode.Sliced;
                sr.size = size;
            }
        }
        // 元のボタンの絵の材質 (マテリアル) は設定画面では映らないので、ふつうの絵の材質にする
        var temp = new GameObject("ZeroTempSprite");
        var material = temp.AddComponent<SpriteRenderer>().sharedMaterial;
        Object.Destroy(temp);
        var text = root.GetComponentInChildren<TextMeshPro>(true);
        if (text == null) return;
        var r = text.GetComponent<MeshRenderer>();
        bool logged = false;
        foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (!logged)
            {
                logged = true;
                Logger.Info($"ボタンの絵: {sr.name} material={sr.sharedMaterial?.name} → {material?.name} scale={sr.transform.lossyScale} order={sr.sortingOrder}→{r?.sortingOrder}", "ZeroSettingUI");
            }
            if (material != null) sr.sharedMaterial = material;
            sr.maskInteraction = SpriteMaskInteraction.None;
            if (r != null)
            {
                sr.sortingLayerID = r.sortingLayerID;
                sr.sortingOrder = r.sortingOrder;
            }
        }
    }

    /// <summary>押せない四角 (背景・値の枠)</summary>
    private static SimpleButton Box(Transform parent, string name, Vector3 pos, Vector2 size, Color32 color, Action onClick = null)
    {
        var b = new SimpleButton(parent, name, pos, color, color, onClick ?? (() => { }), "");
        b.Scale = size;
        if (onClick != null) return b; // 押せる箱 (数字を打ち込む)
        var collider = b.Button.GetComponent<Collider2D>();
        if (collider != null) collider.enabled = false;
        b.Button.enabled = false;
        return b;
    }

    /// <summary>名前などを左寄せにして、入りきらない時は小さくする</summary>
    private static void FitLeft(TextMeshPro label, float width, float maxSize)
    {
        label.horizontalAlignment = HorizontalAlignmentOptions.Left;
        label.rectTransform.sizeDelta = new Vector2(width, RowHeight);
        label.enableAutoSizing = true;
        label.fontSizeMin = 0.9f;
        label.fontSizeMax = maxSize;
    }

    private static RowUI CreateRow(Transform parent, int i)
    {
        var r = new RowUI { Root = new GameObject($"Row{i}") };
        r.Root.layer = optionPanel.layer;
        r.Root.transform.SetParent(parent, false);
        r.Root.transform.localPosition = new Vector3(0f, RowTopY - RowStep * i, 0f);
        var t = r.Root.transform;
        float w = RowRight - RowLeft;
        r.Bg = Box(t, "Bg", new Vector3((RowLeft + RowRight) / 2f, 0f, 0.1f), new Vector2(w, RowHeight), RowColor);
        r.Header = Button(t, "Header", new Vector3((RowLeft + RowRight) / 2f, 0f, 0f), new Vector2(w, RowHeight), 2.2f, "", () => OnHeaderClicked(r), HeaderColor, HeaderHoverColor);
        FitLeft(r.Header.Label, w - 0.3f, 2.2f);
        r.Header.Label.fontStyle = FontStyles.Bold;
        r.Pill = Button(t, "Pill", Vector3.zero, new Vector2(0.58f, 0.38f), 1.75f, "", () => OnPillClicked(r));
        r.Star = Button(t, "Star", new Vector3(-2.08f, 0f, 0f), new Vector2(0.3f, 0.38f), 1.9f, "", () => OnStarClicked(r), ClearColor, NameHoverColor);
        r.Name = Button(t, "Name", Vector3.zero, new Vector2(2f, RowHeight), 2.1f, "", () => OnNameClicked(r), ClearColor, NameHoverColor);
        // マウスを乗せるだけで右に説明を出す
        r.Name.Button.OnMouseOver ??= new();
        r.Name.Button.OnMouseOver.AddListener((Action)(() => OnNameHovered(r)));
        r.Toggle = Button(t, "Toggle", Vector3.zero, new Vector2(1.4f, 0.38f), 1.9f, "", () => OnValueClicked(r, true, 1));
        r.Gear = Button(t, "Gear", new Vector3(2.4f, 0f, 0f), new Vector2(0.4f, 0.38f), 1.5f, "設定", () => OnGearClicked(r));
        r.Reset = Button(t, "Reset", Vector3.zero, new Vector2(0.3f, 0.38f), 1.9f, "<color=#ffd84d>↺</color>", () => OnResetClicked(r), ClearColor, NameHoverColor);
        r.ABox = Box(t, "ABox", Vector3.zero, new Vector2(0.55f, 0.38f), ValueBoxColor, () => BeginTyping(r, true));
        r.AValue = Text(t, "AValue", 2.0f, TextAlignmentOptions.Center, Vector3.zero, new Vector2(0.55f, 0.38f));
        r.AMinus = Button(t, "AMinus", Vector3.zero, new Vector2(0.32f, 0.38f), 1.6f, "◀", () => OnValueClicked(r, true, -1));
        r.APlus = Button(t, "APlus", Vector3.zero, new Vector2(0.32f, 0.38f), 1.6f, "▶", () => OnValueClicked(r, true, 1));
        r.BBox = Box(t, "BBox", new Vector3(1.68f, 0f, 0.05f), new Vector2(0.4f, 0.38f), ValueBoxColor, () => BeginTyping(r, false));
        r.BValue = Text(t, "BValue", 2.0f, TextAlignmentOptions.Center, new Vector3(1.68f, 0f, -0.05f), new Vector2(0.4f, 0.38f));
        r.BMinus = Button(t, "BMinus", new Vector3(1.33f, 0f, 0f), new Vector2(0.32f, 0.38f), 1.6f, "◀", () => OnValueClicked(r, false, -1));
        r.BPlus = Button(t, "BPlus", new Vector3(2.03f, 0f, 0f), new Vector2(0.32f, 0.38f), 1.6f, "▶", () => OnValueClicked(r, false, 1));
        foreach (var v in new[] { r.AValue, r.BValue })
        {
            v.enableAutoSizing = true;
            v.fontSizeMin = 0.8f;
            v.fontSizeMax = 2.0f;
        }
        return r;
    }

    /******** 出す・隠す ********/
    /// <summary>タブを切り替えた時に呼ぶ。MOD のタブでなければ null</summary>
    public static void ShowOptionPanel(TabGroup? tab)
    {
        if (optionPanel == null) return;
        if (tab != shownTab)
        {
            detailRole = null;
            scrollTop = 0;
            ClearSearch();
        }
        shownTab = tab;
        optionPanel.SetActive(tab != null);
        if (tab != null) Rebuild(false);
    }

    private static bool IsRoleTab(TabGroup tab) => tab != TabGroup.ModMainSettings;

    /// <summary>今の画面に出す行を作り直して描く</summary>
    private static void Rebuild(bool resetScroll)
    {
        if (optionPanel == null || shownTab is not TabGroup tab) return;
        if (resetScroll) scrollTop = 0;
        BuildEntries(tab);
        Render();
    }

    private static void BuildEntries(TabGroup tab)
    {
        entries.Clear();
        spawnToRole.Clear();
        foreach (var (role, spawn) in Options.CustomRoleSpawnChances)
            if (spawn != null) spawnToRole[spawn] = role;

        if (detailRole is CustomRoles dr && Options.CustomRoleSpawnChances.TryGetValue(dr, out var detailSpawn))
        {
            Options.CustomRoleCounts.TryGetValue(dr, out var countOpt);
            // 一番上にその役職の行 (オン/オフ・確率・人数) を出して、一覧に戻らなくても変えられるようにする
            entries.Add(new Entry { Kind = EntryKind.Role, Option = detailSpawn, Role = dr });
            AddChildren(detailSpawn, 0, countOpt);
            if (onlyChanged) KeepOnlyChanged();
            return;
        }

        bool roleTab = IsRoleTab(tab);
        bool searching = roleTab && Searching;
        Entry header = null;
        foreach (var option in OptionItem.AllOptions)
        {
            if (option.Tab != tab || option.Parent != null) continue;
            if (!GameOptionsMenuPatch.IsOptionEnabled(option)) continue;
            if (spawnToRole.TryGetValue(option, out var role))
            {
                if (onlyOn && option.GetInt() <= 0) continue;
                if (searching && !MatchesSearch(role)) continue;
                entries.Add(new Entry { Kind = EntryKind.Role, Option = option, Role = role });
                continue;
            }
            if (searching) continue; // 検索中は役職だけを出す
            if (option is TextOptionItem || option.IsHeader)
            {
                header = new Entry { Kind = EntryKind.Header, Option = option };
                entries.Add(header);
                if (option is TextOptionItem) continue;
            }
            // MODの設定は、閉じている見出しの中は出さない (数だけ数える)
            bool hidden = !roleTab && !onlyChanged && !Searching && header != null && !openedHeaders.Contains(header.Option.Id);
            int before = entries.Count;
            entries.Add(new Entry { Kind = EntryKind.Option, Option = option });
            AddChildren(option, 1, null);
            if (header != null) header.Count += entries.Count - before;
            if (hidden) entries.RemoveRange(before, entries.Count - before);
        }
        if (!roleTab && onlyChanged) KeepOnlyChanged();
        if (!roleTab && Searching) KeepOnlyMatched();
        if (roleTab && roleSort != RoleSort.Standard) SortRoles();
    }

    /// <summary>役職の行だけを並べ替える (役職でない設定は上にそのまま残す)</summary>
    private static void SortRoles()
    {
        var others = entries.Where(e => e.Kind != EntryKind.Role).ToList();
        var roles = entries.Where(e => e.Kind == EntryKind.Role).ToList();
        IEnumerable<Entry> sorted = roleSort switch
        {
            RoleSort.Kana => roles.OrderBy(e => RoleTableUI.ReadingOf(e.Role), StringComparer.Ordinal),
            RoleSort.Chance => roles.OrderByDescending(e => e.Option.GetInt()),
            RoleSort.Favorite => roles.OrderByDescending(e => IsFavorite(e.Role)),
            _ => roles,
        };
        entries.Clear();
        entries.AddRange(others);
        entries.AddRange(sorted.ToList()); // OrderBy は同じ順位なら元の順のまま
    }

    /// <summary>初期値から変わっているか (プリセットの番号は数えない)</summary>
    private static bool IsChanged(OptionItem option) => option is not PresetOptionItem && option is not TextOptionItem && option.GetValue() != option.DefaultValue;
    private static bool SubtreeChanged(OptionItem option) => IsChanged(option) || option.Children.Any(SubtreeChanged);

    /// <summary>変えた設定 (と、その上の見出し) だけを残す</summary>
    private static void KeepOnlyChanged()
    {
        var kept = new List<Entry>();
        Entry pendingHeader = null;
        foreach (var e in entries)
        {
            if (e.Kind == EntryKind.Header)
            {
                if (e.Depth == 0) pendingHeader = e;
                continue;
            }
            if (e.Kind == EntryKind.Role) { kept.Add(e); continue; } // 細かい設定の画面の一番上の役職の行は残す
            if (!SubtreeChanged(e.Option)) continue;
            if (pendingHeader != null)
            {
                kept.Add(pendingHeader);
                pendingHeader = null;
            }
            kept.Add(e);
        }
        entries.Clear();
        entries.AddRange(kept);
    }

    private static void OnFilterClicked()
    {
        if (shownTab is TabGroup tab && IsRoleTab(tab) && detailRole == null) onlyOn = !onlyOn;
        else onlyChanged = !onlyChanged;
        Rebuild(true);
    }

    private static bool AnyHeaderOpen()
    {
        foreach (var e in entries)
            if (e.Kind == EntryKind.Header && openedHeaders.Contains(e.Option.Id)) return true;
        return false;
    }

    private static void AddChildren(OptionItem parent, int depth, OptionItem skip)
    {
        foreach (var child in parent.Children)
        {
            if (child == skip || !GameOptionsMenuPatch.IsOptionEnabled(child)) continue;
            if (child is TextOptionItem)
            {
                entries.Add(new Entry { Kind = EntryKind.Header, Option = child, Depth = depth });
                continue;
            }
            entries.Add(new Entry { Kind = EntryKind.Option, Option = child, Depth = depth });
            AddChildren(child, depth + 1, null);
        }
    }

    private static void Render()
    {
        if (shownTab is not TabGroup tab) return;
        bool roleTab = IsRoleTab(tab);
        bool detail = detailRole != null;
        bool roleList = roleTab && !detail;

        // 上の帯
        tabIcon.gameObject.SetActive(!detail);
        tabIcon.sprite = LoadSprite($"Icon_{(tab == TabGroup.ModMainSettings ? "CrewmateRoles" : tab.ToString())}.png", 400f);
        tabTitle.transform.localPosition = new Vector3(detail ? -1.15f : -1.37f, 2.17f, 0f);
        tabTitle.rectTransform.sizeDelta = new Vector2(detail ? 1.5f : 1.95f, 0.45f);
        tabTitle.text = detail
            ? Utils.ColorString(Utils.GetRoleColor(detailRole.Value), Utils.GetRoleName(detailRole.Value)) + "<size=60%><color=#8ccfff> の設定</color></size>"
            : $"<color={(tab == TabGroup.ModMainSettings ? "#ffffff" : TeamColor(tab))}>{GetTabName(tab)}</color>";
        backButton.Button.gameObject.SetActive(detail);
        bool filterOn = roleList ? onlyOn : onlyChanged;
        string filterName = roleList ? "オンだけ" : "変えたものだけ";
        onlyOnButton.Label.text = filterOn ? $"<color=#7dffa8>● {filterName}</color>" : $"○ {filterName}";
        onlyOnButton.NormalSprite.color = filterOn ? SelectedColor : ButtonColor;
        PaintUndoButton(undoButton);
        foldAllButton.Button.gameObject.SetActive(!roleTab && !onlyChanged && !Searching);
        foldAllButton.Label.text = AnyHeaderOpen() ? "全部とじる" : "全部ひらく";
        tabCount.gameObject.SetActive(roleList);
        if (roleList)
        {
            var (on, total) = CountTab(tab);
            tabCount.text = $"オン <b>{on}</b><color=#8ccfff> / {total}</color>";
        }
        SetActive(searchButton, !detail);
        DrawSearchLabel();
        sortButton.Button.gameObject.SetActive(roleList);
        sortButton.Label.text = $"並び：<color={(roleSort == RoleSort.Standard ? "#ffffff" : "#ffd84d")}>{RoleSortNames[(int)roleSort]}</color>";
        colChance.gameObject.SetActive(roleList);
        colCount.gameObject.SetActive(roleList);

        // 行
        int maxTop = Mathf.Max(0, entries.Count - VisibleRowCount);
        scrollTop = Mathf.Clamp(scrollTop, 0, maxTop);
        for (int i = 0; i < rows.Count; i++)
        {
            int idx = scrollTop + i;
            var r = rows[i];
            r.Entry = idx < entries.Count ? entries[idx] : null;
            r.Root.SetActive(r.Entry != null);
            if (r.Entry != null) RenderRow(r, idx);
        }
        emptyText.gameObject.SetActive(entries.Count == 0);
        emptyText.text = Searching && !roleTab ? $"「{searchQuery}」に合う設定はありません\n<size=80%>Esc で検索を消せます</size>"
            : Searching && roleList ? $"「{searchQuery}」に合う役職はありません\n<size=80%>Esc で検索を消せます</size>"
            : onlyOn && roleList ? "オンの役職はありません\n<size=80%>「オンだけ」を押すと全部出ます</size>"
            : onlyChanged && !roleList ? "初期値から変えた設定はありません\n<size=80%>「変えたものだけ」を押すと全部出ます</size>" : "設定はありません";

        // スクロールの印
        bool scrollable = maxTop > 0;
        bool kanaIndex = roleList && roleSort == RoleSort.Kana;
        foreach (var b in new[] { scrollUp, scrollDown }) b.Button.gameObject.SetActive(scrollable);
        foreach (var b in new[] { scrollTrack, scrollThumb }) b.Button.gameObject.SetActive(scrollable && !kanaIndex);
        foreach (var b in kanaButtons) b.Button.gameObject.SetActive(kanaIndex);
        if (scrollable && !kanaIndex)
        {
            float top = RowTopY - 0.25f, bottom = RowTopY - RowStep * (VisibleRowCount - 1) + 0.25f;
            float trackLen = top - bottom;
            scrollTrack.Scale = new Vector2(0.08f, trackLen);
            scrollTrack.Button.transform.localPosition = new Vector3(ScrollX, (top + bottom) / 2f, 0.05f);
            float thumbLen = Mathf.Max(0.25f, trackLen * VisibleRowCount / entries.Count);
            float t = (float)scrollTop / maxTop;
            float y = top - thumbLen / 2f - (trackLen - thumbLen) * t;
            scrollThumb.Scale = new Vector2(0.14f, thumbLen);
            scrollThumb.Button.transform.localPosition = new Vector3(ScrollX, y, 0f);
        }
    }

    private static void SetActive(SimpleButton b, bool active) => b.Button.gameObject.SetActive(active);

    private static void RenderRow(RowUI r, int idx)
    {
        var e = r.Entry;
        var opt = e.Option;
        float indent = 0.22f * e.Depth;
        bool header = e.Kind == EntryKind.Header;
        bool role = e.Kind == EntryKind.Role;
        bool option = e.Kind == EntryKind.Option;
        bool isBool = option && opt is BooleanOptionItem;
        bool fixedValue = opt.IsFixValue;

        SetActive(r.Bg, !header);
        SetActive(r.Header, header);
        SetActive(r.Pill, role);
        SetActive(r.Star, role);
        SetActive(r.Name, !header);
        SetActive(r.Gear, false);
        SetActive(r.Reset, false);
        SetActive(r.Toggle, isBool);
        bool showA = role || (option && !isBool);
        SetActive(r.ABox, showA);
        r.AValue.gameObject.SetActive(showA);
        SetActive(r.AMinus, showA && !fixedValue);
        SetActive(r.APlus, showA && !fixedValue);
        foreach (var b in new[] { r.BBox, r.BMinus, r.BPlus }) SetActive(b, false);
        r.BValue.gameObject.SetActive(false);

        if (header)
        {
            string title = opt is TextOptionItem || opt.IsHeaderName == "" ? opt.GetName(colorLighter: true) : opt.IsHeaderName.Color(opt.NameColor.ShadeColor(-0.3f));
            bool foldable = IsFoldable(e);
            bool open = onlyChanged || openedHeaders.Contains(opt.Id);
            r.Header.Label.text = foldable
                ? $"{(open ? "▼" : "▶")} {title}<size=75%><color=#8ccfff>　{e.Count}こ{(open ? "" : "　押すと開く")}</color></size>"
                : $"<size=110%>◆ {title}</size>";
            r.Header.NormalSprite.color = foldable ? HeaderColor : ClearColor;
            r.Header.HoverSprite.color = foldable ? HeaderHoverColor : ClearColor;
            float hx = (RowLeft + RowRight) / 2f + indent / 2f;
            r.Header.Button.transform.localPosition = new Vector3(hx, 0f, 0f);
            return;
        }

        // オンの役職の行は、縁を役職の色で光らせる
        Color32 bg = idx % 2 == 0 ? RowColor : RowAltColor;
        if (role && opt.GetInt() > 0)
        {
            var c = Color.Lerp(Utils.GetRoleColor(e.Role), Color.white, 0.25f);
            bg = new Color(c.r, c.g, c.b, 0.85f);
        }
        r.Bg.NormalSprite.color = r.Bg.HoverSprite.color = bg;

        if (role)
        {
            bool on = opt.GetInt() > 0;
            r.Pill.Button.transform.localPosition = new Vector3(-2.58f, 0f, 0f);
            r.Pill.Label.text = on ? "オン" : "オフ";
            r.Pill.NormalSprite.color = on ? OnColor : OffColor;
            r.Pill.HoverSprite.color = on ? OnHoverColor : OffHoverColor;

            r.Star.Label.text = IsFavorite(e.Role) ? "<color=#ffd84d>★</color>" : "<color=#5d6c8a>☆</color>";
            // オフの役職は名前を薄くして、オンの役職が目立つようにする
            PlaceName(r, -1.9f, -0.08f, (on ? "" : "<alpha=#80>") + Utils.ColorString(Utils.GetRoleColor(e.Role), Utils.GetRoleName(e.Role)));
            PlaceValue(r, 0.6f, 0.6f, 0.47f, opt.GetString());

            if (Options.CustomRoleCounts.TryGetValue(e.Role, out var count) && GameOptionsMenuPatch.IsOptionEnabled(count))
            {
                foreach (var b in new[] { r.BBox, r.BMinus, r.BPlus }) SetActive(b, !count.IsFixValue || b == r.BBox);
                r.BValue.gameObject.SetActive(true);
                r.BValue.text = count.GetInt().ToString();
            }
            bool hasMore = opt.Children.Any(c => c != count && GameOptionsMenuPatch.IsOptionEnabled(c));
            SetActive(r.Gear, hasMore && detailRole == null); // 細かい設定の画面では出さない (もう開いている)
            return;
        }

        // 設定の行
        bool changed = IsChanged(opt);
        // 変えた設定は、名前の右に「↺ (初めの値に戻す)」を出す
        float nameRight = (isBool ? 0.85f : 0.65f) - (changed && !fixedValue ? 0.32f : 0f);
        if (changed && !fixedValue)
        {
            SetActive(r.Reset, true);
            r.Reset.Button.transform.localPosition = new Vector3(nameRight + 0.16f, 0f, 0f);
        }
        PlaceName(r, RowLeft + 0.08f + indent, nameRight,
            (e.Depth > 0 ? "<color=#5d6c8a>└</color> " : "") + (changed ? "<color=#ffd84d>●</color> " : "") + opt.GetName(colorLighter: true));
        if (isBool)
        {
            bool on = opt.GetBool();
            r.Toggle.Button.transform.localPosition = new Vector3(1.65f, 0f, 0f);
            r.Toggle.Label.text = on ? "オン" : "オフ";
            r.Toggle.NormalSprite.color = on ? OnColor : OffColor;
            r.Toggle.HoverSprite.color = on ? OnHoverColor : OffHoverColor;
        }
        else
        {
            PlaceValue(r, 1.6f, 1.15f, 0.75f, changed ? $"<color=#ffd84d>{opt.GetString()}</color>" : opt.GetString());
        }
    }

    private static void PlaceName(RowUI r, float left, float right, string text)
    {
        float w = right - left;
        r.Name.Scale = new Vector2(w, RowHeight);
        r.Name.Button.transform.localPosition = new Vector3((left + right) / 2f, 0f, 0f);
        FitLeft(r.Name.Label, w - 0.1f, 2.1f);
        r.Name.Label.text = text;
    }

    private static void PlaceValue(RowUI r, float center, float boxWidth, float arrowOffset, string text)
    {
        r.ABox.Scale = new Vector2(boxWidth, 0.38f);
        r.ABox.Button.transform.localPosition = new Vector3(center, 0f, 0.05f);
        r.AValue.rectTransform.sizeDelta = new Vector2(boxWidth - 0.04f, 0.38f);
        r.AValue.transform.localPosition = new Vector3(center, 0f, -0.05f);
        r.AValue.text = text;
        r.AMinus.Button.transform.localPosition = new Vector3(center - arrowOffset, 0f, 0f);
        r.APlus.Button.transform.localPosition = new Vector3(center + arrowOffset, 0f, 0f);
    }

    /******** 押した時 ********/
    private static void OnHeaderClicked(RowUI r)
    {
        var e = r.Entry;
        if (e == null) return;
        if (!IsFoldable(e))
        {
            ShowDescription(e.Option, null);
            return;
        }
        if (!openedHeaders.Add(e.Option.Id)) openedHeaders.Remove(e.Option.Id);
        Rebuild(false);
        ShowDescription(e.Option, null);
    }

    private static void SetAllHeaders(bool open)
    {
        if (shownTab is not TabGroup tab) return;
        foreach (var option in OptionItem.AllOptions)
        {
            if (option.Tab != tab || option.Parent != null || !(option.IsHeader || option is TextOptionItem)) continue;
            if (open) openedHeaders.Add(option.Id);
            else openedHeaders.Remove(option.Id);
        }
        Rebuild(true);
    }

/// <summary>畳める見出しか (MODの設定の一番上の段で、中に設定がある見出し)</summary>
    private static bool IsFoldable(Entry e) => shownTab == TabGroup.ModMainSettings && !Searching && e.Kind == EntryKind.Header && e.Depth == 0 && e.Count > 0;

    /// <summary>名前に乗せた時: 右に説明を出す</summary>
    private static void OnNameHovered(RowUI r)
    {
        var e = r.Entry;
        if (e == null) return;
        ShowDescription(e.Option, e.Kind == EntryKind.Role ? e.Role : null);
    }
    /// <summary>名前を押した時: 役職なら細かい設定を開く (設定が無い役職と、設定の行は説明を出すだけ)</summary>
    private static void OnNameClicked(RowUI r)
    {
        if (r.Gear.Button.gameObject.activeSelf) OnGearClicked(r);
        else OnNameHovered(r);
    }

    /// <summary>↺: その設定だけ初めの値に戻す</summary>
    private static void OnResetClicked(RowUI r)
    {
        var opt = r.Entry?.Option;
        if (opt == null || opt.IsFixValue || !IsChanged(opt)) return;
        RecordUndo($"{opt.GetName()} を初めの値に戻す");
        opt.SetValue(opt.DefaultValue);
        Rebuild(false);
        ShowDescription(opt, null);
    }

    private static void OnStarClicked(RowUI r)
    {
        var e = r.Entry;
        if (e == null || e.Kind != EntryKind.Role) return;
        ToggleFavorite(e.Role);
        Rebuild(false);
    }

    /// <summary>あいうえお順の時: その行 (あ・か・さ…) の最初の役職までスクロールする</summary>
    private static void JumpToKana(int k)
    {
        string start = KanaRows[k];
        int idx = entries.FindIndex(e => e.Kind == EntryKind.Role && string.CompareOrdinal(RoleTableUI.ReadingOf(e.Role), start) >= 0);
        scrollTop = idx < 0 ? entries.Count : idx;
        Render();
    }

    private static void OnGearClicked(RowUI r)
    {
        var e = r.Entry;
        if (e == null || e.Kind != EntryKind.Role) return;
        detailRole = e.Role;
        ShowDescription(e.Option, e.Role);
        Rebuild(true);
    }

    /// <summary>オン/オフ: 0% ↔ 100% (オンにした時に人数が 0 なら 1 にする)</summary>
    private static void OnPillClicked(RowUI r)
    {
        var e = r.Entry;
        if (e == null || e.Option is not IntegerOptionItem spawn) return;
        bool on = spawn.GetInt() <= 0;
        RecordUndo($"{e.Role} を{(on ? "オン" : "オフ")}");
        spawn.SetValue(spawn.Rule.GetNearestIndex(on ? 100 : 0));
        if (on) ResetCountToOne(e.Role);
        Rebuild(false);
    }

    /// <summary>役職をオフからオンにした時 (0% から上げた時) は、人数を 1 にする</summary>
    private static void ResetCountToOne(CustomRoles role)
    {
        if (Options.CustomRoleCounts.TryGetValue(role, out var count) && count is IntegerOptionItem countItem && !count.IsFixValue && count.GetInt() != 1)
            count.SetValue(countItem.Rule.GetNearestIndex(1));
    }
    /// <summary>確率を変えた後に呼ぶ (before = 変える前の値)。0% から上がったら人数を 1 にする</summary>
    private static void AfterSpawnChanged(Entry e, int before)
    {
        if (e?.Kind == EntryKind.Role && before <= 0 && e.Option.GetInt() > 0) ResetCountToOne(e.Role);
    }

    /// <param name="first">true: 1 つ目の値 (役職なら確率)  false: 役職の人数</param>
    private static void OnValueClicked(RowUI r, bool first, int direction)
    {
        var e = r.Entry;
        if (e == null) return;
        var opt = e.Option;
        if (!first && !Options.CustomRoleCounts.TryGetValue(e.Role, out opt)) return;
        if (opt.IsFixValue) return;

        bool shift = Input.GetKey(KeyCode.LeftShift);
        int next = opt.GetValue() + direction * (shift ? 5 : 1);
        if (shift)
        {
            int maxIndex = opt switch
            {
                StringOptionItem s => s.Selections.Length - 1,
                PresetOptionItem => OptionItem.NumPresets - 1,
                BooleanOptionItem => 1,
                IntegerOptionItem i => i.Rule.GetNearestIndex(i.Rule.MaxValue),
                FloatOptionItem f => f.Rule.GetNearestIndex(f.Rule.MaxValue),
                _ => next,
            };
            next = Mathf.Clamp(next, 0, maxIndex);
        }
        if (opt is not PresetOptionItem) RecordUndo(opt.Name);
        int beforeValue = opt.GetInt();
        opt.SetValue(next);
        if (first) AfterSpawnChanged(e, beforeValue);
        if (opt is PresetOptionItem)
        {
            GameOptionsMenuPatch.UpdateSettings();
            GameSettingMenuPatch.NotifyPresetChanged();
        }
        else if (opt.Name == "GameMode")
        {
            GameOptionsMenuPatch.UpdateSettings();
        }
        Rebuild(false);
    }

    /// <summary>右の説明欄に説明を出す (前の画面の、名前を押した時と同じ文)</summary>
    private static void ShowDescription(OptionItem option, CustomRoles? role)
    {
        try
        {
            if (settingMenu == null || settingMenu.MenuDescriptionText == null || option == null) return;
            string info;
            if (role != null) info = Utils.GetRoleInfoLongWithColor(role.Value);
            else if (Enum.TryParse(typeof(CustomRoles), option.Name, true, out var r)) info = Utils.GetRoleInfoLongWithColor((CustomRoles)r);
            else
            {
                string desc = Translator.GetString(option.Name + "InfoLong", option.ReplacementDictionary);
                if (desc.StartsWith("<INVALID:")) desc = Translator.GetString("OptionNoExplanation");
                info = $"<b>{option.GetName(colorLighter: true)}</b>\n{desc}";
            }
            settingMenu.MenuDescriptionText.DestroyTranslator();
            settingMenu.MenuDescriptionText.text = info;
        }
        catch (Exception ex) { Logger.Exception(ex, "ZeroSettingUI"); }
    }

    private static void Scroll(int delta)
    {
        int before = scrollTop;
        scrollTop += delta;
        Render();
        if (before == scrollTop) return;
    }

    /// <summary>設定の画面が出ている間、マウスのホイールでスクロールする</summary>
    [HarmonyLib.HarmonyPatch(typeof(ModManager), nameof(ModManager.LateUpdate))]
    private static class OptionScrollPatch
    {
        public static void Postfix()
        {
            try
            {
                if (optionPanel == null || !optionPanel.activeInHierarchy) return;
                var wheel = Input.mouseScrollDelta.y;
                if (Mathf.Abs(wheel) < 0.01f) return;
                Scroll(wheel > 0 ? -2 : 2);
            }
            catch (Exception ex) { Logger.Exception(ex, "ZeroSettingUI"); }
        }
    }

    /// <summary>ほかの所 (プリセット・ロビー投票など) で設定が変わった時に、出ている画面を描き直す</summary>
    public static void RefreshOptionPanel()
    {
        if (optionPanel != null && optionPanel.activeInHierarchy) Rebuild(false);
    }

    private static void ClearOptionPanel()
    {
        settingMenu = null;
        optionPanel = null;
        shownTab = null;
        tabIcon = null;
        tabTitle = tabCount = colChance = colCount = emptyText = null;
        searchButton = null;
        ClearSearch();
        backButton = onlyOnButton = foldAllButton = undoButton = sortButton = scrollUp = scrollDown = scrollTrack = scrollThumb = null;
        rows.Clear();
        entries.Clear();
        kanaButtons.Clear();
    }
}
