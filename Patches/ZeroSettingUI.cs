using System;
using System.Collections.Generic;
using TMPro;
using TownOfHostY.Modules;
using TownOfHostY.Roles.Core;
using TownOfHostY.Templates;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TownOfHostY;

/// <summary>
/// TOH_Zero 用のルーム設定画面の見た目(左メニュー・ヘッダー・プリセット画面)
/// 位置や大きさは下の「レイアウト調整用」の定数でまとめて調整できる
/// </summary>
public static class ZeroSettingUI
{
    // ==== レイアウト調整用 ====
    // 左メニューのボタン (GameSettingMenu 内の座標)
    public const float TabX = -3.94f;
    public const float TabTopY = 1.58f;
    public const float TabStepY = 0.44f;
    private static readonly Vector2 TabColliderSize = new(2.24f, 0.4f);
    private const float TabPpu = 250f; // 560x100px → 2.24x0.4
    // 左上のロゴ
    private static readonly Vector3 HeaderLogoPos = new(-3.94f, 2.12f, -3f);
    private const float HeaderLogoPpu = 270f;
    // パネルの色
    private static readonly Color PanelColor = new(0.07f, 0.1f, 0.2f, 1f);
    private static readonly Color LeftSideColor = new(0.03f, 0.05f, 0.12f, 1f);
    // プリセット画面 (GameSettingMenu 内の座標)
    private static readonly Vector3 PresetPanelPos = new(0.9f, 0f, -5f);
    private static readonly Color32 ButtonColor = new(26, 44, 82, 255);
    private static readonly Color32 ButtonHoverColor = new(52, 96, 160, 255);
    private static readonly Color32 DangerColor = new(92, 30, 44, 255);
    private static readonly Color32 DangerHoverColor = new(150, 48, 70, 255);

    // 左メニューの並び順
    public const int PresetTabIndex = 0;
    public const int GameSettingsTabIndex = 1;
    public static int GetTabDisplayIndex(TabGroup tab) => tab switch
    {
        TabGroup.ModMainSettings => 2,
        TabGroup.ImpostorRoles => 3,
        TabGroup.MadmateRoles => 4,
        TabGroup.CrewmateRoles => 5,
        TabGroup.NeutralRoles => 6,
        TabGroup.Addons => 7,
        TabGroup.UnitRoles => 8,
        _ => 9,
    };
    public static string GetTabName(TabGroup tab) => tab switch
    {
        TabGroup.ModMainSettings => "MODの設定",
        TabGroup.ImpostorRoles => "インポスター",
        TabGroup.MadmateRoles => "マッドメイト",
        TabGroup.CrewmateRoles => "クルーメイト",
        TabGroup.NeutralRoles => "ニュートラル",
        TabGroup.Addons => "属性",
        TabGroup.UnitRoles => "コンビネーション",
        _ => tab.ToString(),
    };

    private static readonly Dictionary<string, Sprite> spriteCache = new();
    public static Sprite LoadSprite(string file, float ppu)
    {
        var key = $"{file}@{ppu}";
        if (spriteCache.TryGetValue(key, out var cached) && cached != null) return cached;
        var sprite = Utils.LoadSprite($"TownOfHost_Zero.Resources.{file}", ppu);
        if (sprite != null) sprite.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
        spriteCache[key] = sprite;
        return sprite;
    }

    /******** 左メニュー ********/
    public static void StyleTabButton(PassiveButton button, string key, int displayIndex)
    {
        if (button == null) return;
        var label = button.GetComponentInChildren<TextMeshPro>();
        if (label != null)
        {
            label.DestroyTranslator();
            label.text = "";
        }

        var normal = LoadSprite($"Tab_Small_{key}.png", TabPpu);
        var active = LoadSprite($"Tab_Active_{key}.png", TabPpu);
        SetButtonSprite(button.inactiveSprites, normal);
        SetButtonSprite(button.activeSprites, active);
        SetButtonSprite(button.selectedSprites, active);

        button.transform.localPosition = new Vector3(TabX, TabTopY - TabStepY * displayIndex, 0f);
        button.transform.localScale = Vector3.one;

        var collider = button.GetComponent<BoxCollider2D>();
        if (collider != null)
        {
            collider.size = TabColliderSize;
            collider.offset = Vector2.zero;
        }
    }
    private static void SetButtonSprite(GameObject obj, Sprite sprite)
    {
        if (obj == null) return;
        var renderer = obj.GetComponent<SpriteRenderer>();
        if (renderer == null) return;
        renderer.sprite = sprite;
        renderer.drawMode = SpriteDrawMode.Simple;
        renderer.color = Color.white;
        obj.transform.localScale = Vector3.one;
        obj.transform.localPosition = new Vector3(0f, 0f, obj.transform.localPosition.z);
    }

    /******** パネル・ヘッダー ********/
    public static void ApplyPanelStyle(GameSettingMenu menu)
    {
        var panel = menu.transform.Find("PanelSprite")?.GetComponent<SpriteRenderer>();
        if (panel != null) panel.color = PanelColor;
        var leftSide = menu.transform.Find("PanelSprite/LeftSideTint")?.GetComponent<SpriteRenderer>();
        if (leftSide != null) leftSide.color = LeftSideColor;

        // 元の「ゲーム設定」の見出しは隠してロゴに置き換える
        menu.transform.Find("GameSettingsLabel")?.gameObject.SetActive(false);

        var logo = new GameObject("ZeroHeaderLogo");
        logo.layer = menu.gameObject.layer;
        logo.transform.SetParent(menu.transform, false);
        logo.transform.localPosition = HeaderLogoPos;
        var renderer = logo.AddComponent<SpriteRenderer>();
        renderer.sprite = LoadSprite("SettingHeaderLogo.png", HeaderLogoPpu);
    }

    /******** プリセット画面 ********/
    // 左: 項目のリスト(マウスのホイールでスクロール)  右: 選んだ項目の説明と実行ボタン
    private static GameObject presetPanel;
    private static TextMeshPro presetNameText;
    private static TextMeshPro descriptionText;
    private static TextMeshPro scrollUpMark;
    private static TextMeshPro scrollDownMark;
    private static readonly List<SimpleButton> listButtons = new();
    private static SimpleButton runButton;
    private static SimpleButton ruleTeamButton;
    private static SimpleButton ruleEachButton;
    private static TextMeshPro ruleTitleText;
    private static readonly string[] actionLabels = { "闇鍋", "属性入り闇鍋", "Zero闇鍋", "ネタ役闇鍋", "指定闇鍋", "ネタ役", "バニラ役", "役職をリセット", "人狼モード" };
    private const int ChaosIndex = 0;
    private const int ChaosAddonIndex = 1;
    private const int ZeroChaosIndex = 2;
    private const int JokeChaosIndex = 3;
    private const int DesignatedMixIndex = 4;
    private const int JokeToggleIndex = 5;
    private const int VanillaToggleIndex = 6;
    private const int ResetActionIndex = 7;
    private const int WerewolfIndex = 8;
    /// <summary>リストに並べる順番(actionLabels の番号)</summary>
    private static readonly int[] DisplayOrder = { ChaosIndex, ChaosAddonIndex, ZeroChaosIndex, JokeChaosIndex, DesignatedMixIndex, WerewolfIndex, JokeToggleIndex, VanillaToggleIndex, ResetActionIndex };
    /// <summary>リストに一度に見える数</summary>
    private const int VisibleRows = 6;
    private const float ListX = -1.75f;
    private const float ListTopY = 0.72f;
    private const float RowStep = 0.47f;
    private const float RightX = 1.6f;
    private static readonly Color32 SelectedColor = new(70, 120, 200, 255);
    private static int selectedAction = ChaosIndex;
    private static int scrollOffset;
    /// <summary>リストの文字。指定闇鍋・人狼モード・ネタ役・バニラ役はオン/オフの状態も出す</summary>
    private static string LabelFor(int index) => index switch
    {
        DesignatedMixIndex => $"指定闇鍋：{(DesignatedMix.Active ? "<color=#7dffa8>オン</color>" : "オフ")}",
        WerewolfIndex => $"人狼モード：{(WerewolfMode.Active ? "<color=#7dffa8>オン</color>" : "オフ")}",
        JokeToggleIndex => $"ネタ役：{(JokeRoles.Visible ? "<color=#7dffa8>表示</color>" : "非表示")}",
        VanillaToggleIndex => $"バニラ役：{(VanillaRoles.Visible ? "<color=#7dffa8>表示</color>" : "非表示")}",
        _ => actionLabels[index],
    };
    /// <summary>右側に出す説明</summary>
    private static string DescriptionFor(int index) => index switch
    {
        ChaosIndex => "<b>闇鍋</b>\n\nすべての役職を 出現率100%・最大1人 にします(属性は変えません)。\n\n<color=#9fb8e0>押すと確認が出ます。</color>",
        ChaosAddonIndex => "<b>属性入り闇鍋</b>\n\nすべての役職と属性を 出現率100%・最大1人 にします。\n\n<color=#9fb8e0>押すと確認が出ます。</color>",
        ZeroChaosIndex => "<b>Zero闇鍋</b>\n\nTOH_Zero で追加した役職だけを 100%・最大1人 にして、ほかはすべて 0% にします。\n\n<color=#9fb8e0>押すと確認が出ます。</color>",
        JokeChaosIndex => "<b>ネタ役闇鍋</b>\n\nネタ役だけを 100%・最大1人 にして、ほかはすべて 0% にします(ネタ役は表示になります)。\n\n<color=#9fb8e0>押すと確認が出ます。</color>",
        DesignatedMixIndex => "<b>指定闇鍋</b>\n\n役職を全部リセットして、全員が「/add 役職名」で好きな役職を入れられるようにします。\nもう一度押すと元に戻ります。",
        WerewolfIndex => "<b>人狼モード</b>\n\nタスクターンが無く、会議だけで進むモードです。会議が終わると夜に選ばれた人が死に、すぐ次の会議になります。\nインポスターは「自投票 → 投票」でキルする人を選びます。使える役職だけが設定に出ます。",
        JokeToggleIndex => "<b>ネタ役</b>\n\n表示の時だけ、ネタ役が設定に出て、闇鍋・属性入り闇鍋にも入ります。\n非表示だと出現しません。",
        VanillaToggleIndex => "<b>バニラ役</b>\n\n表示の時だけ、バニラの役職(エンジニアなど)が設定に出て、闇鍋・属性入り闇鍋にも入ります。\n非表示だと出現しません。",
        ResetActionIndex => "<b>役職をリセット</b>\n\nすべての役職と属性を 0% にします。\n\n<color=#ff8080>押すと確認が出ます。</color>",
        _ => "",
    };
    /// <summary>実行ボタンの文字</summary>
    private static string RunLabelFor(int index) => index switch
    {
        DesignatedMixIndex => DesignatedMix.Active ? "指定闇鍋をやめる" : "指定闇鍋にする",
        WerewolfIndex => WerewolfMode.Active ? "人狼モードをやめる" : "人狼モードにする",
        JokeToggleIndex => JokeRoles.Visible ? "非表示にする" : "表示にする",
        VanillaToggleIndex => VanillaRoles.Visible ? "非表示にする" : "表示にする",
        _ => "実行",
    };
    /// <summary>押したらすぐ切り替える項目(確認なし)</summary>
    private static bool IsToggle(int index) => index is JokeToggleIndex or VanillaToggleIndex or WerewolfIndex;
    /// <summary>TOH_Zero で追加した役職(オリジナル・ほかの MOD からの移植の両方。Zero闇鍋の対象)。新しく作ったら追加する</summary>
    public static readonly HashSet<CustomRoles> ZeroOriginalRoles = new()
    {
        CustomRoles.Mimic,
        CustomRoles.HalfKiller,
        CustomRoles.EvilAnt,
        CustomRoles.Frenzy,
        CustomRoles.MadUnknown,
        CustomRoles.WaveCannon, // SuperNewRoles から移植
        CustomRoles.WaveCannonJackal, // SuperNewRoles から移植
        CustomRoles.MadLaser, // ネタ役(非表示の時は入らない)
        CustomRoles.Blizzard,
        CustomRoles.Krampus,
        CustomRoles.RiftKiller,
        CustomRoles.GingerMan,
        CustomRoles.FriedPotato,
        CustomRoles.MadFriedPotato,
        CustomRoles.SpeedStar,
        CustomRoles.MindReader,
        CustomRoles.GuardDog, // 人狼ジャッジメントより
        CustomRoles.Santa, // SuperNewRoles から移植
        CustomRoles.Rudolph, // クリスマス役職(1月からネタ役)
        CustomRoles.Bestie,
        CustomRoles.Accuser,
        CustomRoles.Caribou,
        CustomRoles.Reindeer,
        CustomRoles.Unconscious,
        CustomRoles.Zeus,
        CustomRoles.Infectioner,
        CustomRoles.KitsuneSpirit,
        CustomRoles.NineTailedFox,
        CustomRoles.Neet, // ExtremeRoles から移植
        CustomRoles.Stefinder, // SuperNewRoles から移植
        CustomRoles.Scarlet, // Nebula on the Ship から移植
        CustomRoles.DepriveLover,
        CustomRoles.Samurai, // MoreRolesPlus から移植
        CustomRoles.Archivist,
        CustomRoles.SignalAndCalling,
        CustomRoles.NoLimiter, // ネタ役(非表示の時は入らない)
        CustomRoles.FirstVictim, // ネタ役
        CustomRoles.Thief, // ネタ役
    };
    private static int pendingAction = -1;
    private static float pendingTime;
    private const float ConfirmSeconds = 4f;

    public static void CreatePresetPanel(GameSettingMenu menu)
    {
        listButtons.Clear();
        pendingAction = -1;
        scrollOffset = 0;

        presetPanel = new GameObject("ZeroPresetPanel");
        presetPanel.layer = menu.gameObject.layer;
        presetPanel.transform.SetParent(menu.transform, false);
        presetPanel.transform.localPosition = PresetPanelPos;
        var parent = presetPanel.transform;

        var title = TMPTemplate.Create("PresetTitle", "プリセット", Color.white, 3.0f, TextAlignmentOptions.Center, true, parent);
        title.transform.localPosition = new Vector3(0f, 2.05f, 0f);
        title.fontStyle = FontStyles.Bold;

        var caption = TMPTemplate.Create("PresetCaption", "現在のプリセット", new Color(0.7f, 0.85f, 1f), 1.8f, TextAlignmentOptions.Center, true, parent);
        caption.transform.localPosition = new Vector3(0f, 1.62f, 0f);

        presetNameText = TMPTemplate.Create("PresetName", "", new Color(1f, 0.9f, 0.4f), 2.6f, TextAlignmentOptions.Center, true, parent);
        presetNameText.transform.localPosition = new Vector3(0f, 1.25f, 0f);
        presetNameText.fontStyle = FontStyles.Bold;

        var prev = new SimpleButton(parent, "PresetPrev", new Vector3(-2f, 1.25f, 0f), ButtonColor, ButtonHoverColor, (Action)(() => ChangePreset(-1)), "◀");
        prev.Scale = new Vector2(0.6f, 0.45f);
        prev.FontSize = 2.4f;
        var next = new SimpleButton(parent, "PresetNext", new Vector3(2f, 1.25f, 0f), ButtonColor, ButtonHoverColor, (Action)(() => ChangePreset(1)), "▶");
        next.Scale = new Vector2(0.6f, 0.45f);
        next.FontSize = 2.4f;

        // 左: 項目のリスト
        foreach (var actionIndex in DisplayOrder)
        {
            int i = actionIndex;
            bool danger = i == ResetActionIndex;
            var button = new SimpleButton(
                parent, $"PresetItem{i}", Vector3.zero,
                danger ? DangerColor : ButtonColor, danger ? DangerHoverColor : ButtonHoverColor,
                (Action)(() => Select(i)), LabelFor(i));
            button.Scale = new Vector2(2.8f, 0.42f);
            button.FontSize = 2.1f;
            listButtons.Add(button);
        }
        scrollUpMark = TMPTemplate.Create("PresetScrollUp", "▲", new Color(0.6f, 0.75f, 1f), 1.6f, TextAlignmentOptions.Center, true, parent);
        scrollUpMark.transform.localPosition = new Vector3(ListX, ListTopY + 0.3f, 0f);
        scrollDownMark = TMPTemplate.Create("PresetScrollDown", "▼", new Color(0.6f, 0.75f, 1f), 1.6f, TextAlignmentOptions.Center, true, parent);
        scrollDownMark.transform.localPosition = new Vector3(ListX, ListTopY - RowStep * VisibleRows + 0.2f, 0f);

        // 右: 説明・実行ボタン・人狼モードのキルの決まり
        descriptionText = TMPTemplate.Create("PresetDescription", "", Color.white, 1.35f, TextAlignmentOptions.TopLeft, true, parent);
        descriptionText.enableWordWrapping = true;
        descriptionText.rectTransform.sizeDelta = new Vector2(3.0f, 1.6f);
        descriptionText.transform.localPosition = new Vector3(RightX, 0.1f, 0f); // 上の端は 0.9

        // 人狼モードの時だけ: キルの決まりの見出しと 2 つのボタン(説明の下・実行ボタンの上)
        ruleTitleText = TMPTemplate.Create("WerewolfRuleTitle", "<color=#ffd84d>インポスターのキル</color>", Color.white, 1.4f, TextAlignmentOptions.Left, true, parent);
        ruleTitleText.enableWordWrapping = false;
        ruleTitleText.rectTransform.sizeDelta = new Vector2(3.0f, 0.3f);
        ruleTitleText.transform.localPosition = new Vector3(RightX, -0.75f, 0f);

        ruleTeamButton = new SimpleButton(parent, "WerewolfRuleTeam", new Vector3(RightX, -1.07f, 0f), ButtonColor, ButtonHoverColor,
            (Action)(() => { WerewolfMode.SetTeamKill(true); UpdatePresetPanel(); }), "");
        ruleTeamButton.Scale = new Vector2(3.0f, 0.38f);
        ruleTeamButton.FontSize = 1.7f;
        ruleEachButton = new SimpleButton(parent, "WerewolfRuleEach", new Vector3(RightX, -1.47f, 0f), ButtonColor, ButtonHoverColor,
            (Action)(() => { WerewolfMode.SetTeamKill(false); UpdatePresetPanel(); }), "");
        ruleEachButton.Scale = new Vector2(3.0f, 0.38f);
        ruleEachButton.FontSize = 1.7f;
        // ●/○ の位置がそろうように、文字は左寄せにする
        foreach (var b in new[] { ruleTeamButton, ruleEachButton })
        {
            b.Label.horizontalAlignment = HorizontalAlignmentOptions.Left;
            b.Label.enableWordWrapping = false;
            b.Label.rectTransform.sizeDelta = new Vector2(2.7f, 0.36f);
        }

        runButton = new SimpleButton(parent, "PresetRun", new Vector3(RightX, -2.0f, 0f), ButtonColor, ButtonHoverColor,
            (Action)OnRunClicked, "実行");
        runButton.Scale = new Vector2(2.4f, 0.45f);
        runButton.FontSize = 2.2f;

        var note = TMPTemplate.Create("PresetNote",
            "<color=#9fb8e0>※今選んでいるプリセットだけが変わります　マウスのホイールでリストをスクロールできます</color>",
            Color.white, 1.1f, TextAlignmentOptions.Center, true, parent);
        note.transform.localPosition = new Vector3(0f, -2.55f, 0f);

        UpdatePresetPanel();
        presetPanel.SetActive(false);
    }

    public static void SetPresetPanelActive(bool active)
    {
        if (presetPanel == null) return;
        presetPanel.SetActive(active);
        if (active) UpdatePresetPanel();
    }

    private static void UpdatePresetPanel()
    {
        if (presetNameText != null && OptionItem.FastOptions.TryGetValue(OptionItem.PresetId, out var preset))
            presetNameText.text = preset.GetString();
        pendingAction = -1;
        LayoutList();
        if (descriptionText != null) descriptionText.text = DescriptionFor(selectedAction);
        bool werewolf = selectedAction == WerewolfIndex;
        if (ruleTitleText != null) ruleTitleText.gameObject.SetActive(werewolf);
        foreach (var (button, team) in new[] { (ruleTeamButton, true), (ruleEachButton, false) })
        {
            if (SimpleButton.IsNullOrDestroyed(button)) continue;
            button.Button.gameObject.SetActive(werewolf);
            bool on = WerewolfMode.TeamKill == team;
            button.Label.text = (on ? "<color=#7dffa8>● </color>" : "○ ") + Translator.GetString(team ? "WerewolfKillTeam" : "WerewolfKillEach");
            button.NormalSprite.color = on ? SelectedColor : ButtonColor;
        }
        if (!SimpleButton.IsNullOrDestroyed(runButton))
        {
            runButton.Label.text = RunLabelFor(selectedAction);
            bool danger = selectedAction == ResetActionIndex;
            runButton.NormalSprite.color = danger ? DangerColor : ButtonColor;
            runButton.HoverSprite.color = danger ? DangerHoverColor : ButtonHoverColor;
        }
    }

    /// <summary>リストを今のスクロール位置で並べる(見えない分は隠す)</summary>
    private static void LayoutList()
    {
        scrollOffset = Mathf.Clamp(scrollOffset, 0, Mathf.Max(0, listButtons.Count - VisibleRows));
        for (int row = 0; row < listButtons.Count; row++)
        {
            var button = listButtons[row];
            if (SimpleButton.IsNullOrDestroyed(button)) continue;
            int index = DisplayOrder[row];
            int visibleRow = row - scrollOffset;
            bool visible = visibleRow >= 0 && visibleRow < VisibleRows;
            button.Button.gameObject.SetActive(visible);
            if (!visible) continue;
            button.Button.transform.localPosition = new Vector3(ListX, ListTopY - RowStep * visibleRow, 0f);
            button.Label.text = LabelFor(index);
            bool danger = index == ResetActionIndex;
            button.NormalSprite.color = index == selectedAction ? SelectedColor : danger ? DangerColor : ButtonColor;
        }
        if (scrollUpMark != null) scrollUpMark.gameObject.SetActive(scrollOffset > 0);
        if (scrollDownMark != null) scrollDownMark.gameObject.SetActive(scrollOffset + VisibleRows < listButtons.Count);
    }

    private static void Select(int index)
    {
        selectedAction = index;
        UpdatePresetPanel();
    }

    /// <summary>プリセット画面が出ている間、マウスのホイールでリストをスクロールする</summary>
    private static void UpdateScroll()
    {
        if (presetPanel == null || !presetPanel.activeInHierarchy) return;
        var wheel = Input.mouseScrollDelta.y;
        if (Mathf.Abs(wheel) < 0.01f) return;
        int before = scrollOffset;
        scrollOffset += wheel > 0 ? -1 : 1;
        LayoutList();
        if (before != scrollOffset) pendingAction = -1;
    }
    [HarmonyLib.HarmonyPatch(typeof(ModManager), nameof(ModManager.LateUpdate))]
    private static class PresetScrollPatch
    {
        public static void Postfix()
        {
            try { UpdateScroll(); }
            catch (Exception ex) { Logger.Exception(ex, "ZeroSettingUI"); }
        }
    }

    private static void ChangePreset(int delta)
    {
        if (!OptionItem.FastOptions.TryGetValue(OptionItem.PresetId, out var preset)) return;
        preset.SetValue(preset.CurrentValue + delta);
        GameSettingMenuPatch.NotifyPresetChanged();
        GameOptionsMenuPatch.RefreshChildSettings();
        UpdatePresetPanel();
    }

    private static void OnRunClicked()
    {
        int index = selectedAction;
        // ネタ役・バニラ役・人狼モードは押したらすぐ切り替える
        if (IsToggle(index))
        {
            switch (index)
            {
                case JokeToggleIndex: JokeRoles.SetVisible(!JokeRoles.Visible); break;
                case VanillaToggleIndex: VanillaRoles.SetVisible(!VanillaRoles.Visible); break;
                case WerewolfIndex: WerewolfMode.SetActive(!WerewolfMode.Active); break;
            }
            OptionSaver.Save();
            GameOptionsMenuPatch.RefreshChildSettings();
            UpdatePresetPanel();
            return;
        }

        // 誤操作防止: 4秒以内にもう一度押したら実行
        if (pendingAction == index && Time.time - pendingTime <= ConfirmSeconds)
        {
            RunAction(index);
            UpdatePresetPanel();
            if (index != DesignatedMixIndex && !SimpleButton.IsNullOrDestroyed(runButton))
                runButton.Label.text = "<color=#7dffa8>完了！</color>";
            return;
        }

        UpdatePresetPanel();
        pendingAction = index;
        pendingTime = Time.time;
        if (!SimpleButton.IsNullOrDestroyed(runButton)) runButton.Label.text = "<color=#ffd84d>もう一度押すと実行</color>";
    }
    /// <summary>プリセット画面のボタンの処理(確認なし)。ロビー投票(/gr)からも使う</summary>
    private static void RunAction(int index)
    {
        switch (index)
        {
            case ChaosIndex: SetAllRoles(includeRoles: true, includeAddons: false, on: true); break;
            case ChaosAddonIndex: SetAllRoles(includeRoles: true, includeAddons: true, on: true); break;
            case ZeroChaosIndex: SetAllRoles(includeRoles: true, includeAddons: true, on: true, onlyRoles: ZeroOriginalRoles); break;
            case JokeChaosIndex:
                // ネタ役だけをオンにする(非表示なら表示にする)
                if (!JokeRoles.Visible) JokeRoles.SetVisible(true);
                SetAllRoles(includeRoles: true, includeAddons: true, on: true, onlyRoles: JokeRoles.Roles);
                break;
            case ResetActionIndex: SetAllRoles(includeRoles: true, includeAddons: true, on: false); break;
            case DesignatedMixIndex:
                if (DesignatedMix.Active) DesignatedMix.TurnOff();
                else DesignatedMix.TurnOn();
                break;
        }
    }

    /// <summary>ロビー投票(/gr)で選べるゲームルール(役職をリセットは除く)。(表示名, 実行する処理)</summary>
    public static List<(string label, Action apply)> VoteRules()
    {
        var list = new List<(string, Action)>();
        foreach (var i in new[] { ChaosIndex, ChaosAddonIndex, ZeroChaosIndex, JokeChaosIndex })
        {
            var idx = i;
            list.Add((actionLabels[idx], () => RunAction(idx)));
        }
        // 指定闇鍋: 選ばれたら指定闇鍋にする(もうオンなら何もしない)
        list.Add(("指定闇鍋", () => { if (!DesignatedMix.Active) DesignatedMix.TurnOn(); }));
        bool jokeOn = !JokeRoles.Visible;
        list.Add((jokeOn ? "ネタ役を表示にする" : "ネタ役を非表示にする", () => JokeRoles.SetVisible(jokeOn)));
        bool vanillaOn = !VanillaRoles.Visible;
        list.Add((vanillaOn ? "バニラ役を表示にする" : "バニラ役を非表示にする", () => VanillaRoles.SetVisible(vanillaOn)));
        bool werewolfOn = !WerewolfMode.Active;
        list.Add((werewolfOn ? "人狼モードにする" : "人狼モードをやめる", () => WerewolfMode.SetActive(werewolfOn)));
        return list;
    }

    /// <summary>ロビー投票で決まったルールを実行した後に、設定画面の表示を更新する</summary>
    public static void AfterVoteApplied()
    {
        GameOptionsMenuPatch.RefreshChildSettings();
        if (presetPanel != null) UpdatePresetPanel();
    }

    /// <summary>役職(と属性)の出現率・最大数をまとめて設定する</summary>
    /// <summary>全役職・属性を 0% にする(指定闇鍋の開始時)</summary>
    public static void ResetAllRoles() => SetAllRoles(includeRoles: true, includeAddons: true, on: false);

    /// <summary>1つの役職を 100% / 最大1 にする(on=false なら 0%)。指定闇鍋の /add 用</summary>
    public static void SetRole(CustomRoles role, bool on)
    {
        if (!Options.CustomRoleSpawnChances.TryGetValue(role, out var spawn)) return;
        SetRawValue(spawn, spawn.Rule.GetNearestIndex(on ? 100 : 0));
        if (Options.CustomRoleCounts.TryGetValue(role, out var count) && count is IntegerOptionItem countItem && !count.IsFixValue)
            SetRawValue(count, countItem.Rule.GetNearestIndex(on ? 1 : 0));
        OptionSaver.Save();
        GameOptionsMenuPatch.RefreshChildSettings();
    }

    /// <param name="onlyRoles">指定した時は、その役職だけを on にし、それ以外はすべて 0% にする(Zero闇鍋)</param>
    private static void SetAllRoles(bool includeRoles, bool includeAddons, bool on, HashSet<CustomRoles> onlyRoles = null)
    {
        foreach (var (role, spawn) in Options.CustomRoleSpawnChances)
        {
            if (spawn == null || spawn.Tab == TabGroup.ModMainSettings) continue;
            bool isAddon = spawn.Tab == TabGroup.Addons;
            if (isAddon ? !includeAddons : !includeRoles) continue;

            // ネタ役・バニラ役が非表示の時は、それらはオンにしない
            bool enable = on && (onlyRoles == null || onlyRoles.Contains(role)) && !JokeRoles.IsDisabled(role) && !VanillaRoles.IsDisabled(role) && !WerewolfMode.IsDisabled(role);
            // オンにする時は、今のゲームモードで表示されていない役職は触らない
            if (enable && spawn.IsHiddenOn(Options.CurrentGameMode)) continue;

            SetRawValue(spawn, spawn.Rule.GetNearestIndex(enable ? 100 : 0));
            if (Options.CustomRoleCounts.TryGetValue(role, out var count) && count is IntegerOptionItem countItem && !count.IsFixValue)
                SetRawValue(count, countItem.Rule.GetNearestIndex(enable ? 1 : 0));
        }
        OptionSaver.Save();
        GameOptionsMenuPatch.RefreshChildSettings();
    }
    // 1件ずつ保存・画面更新すると重いので、値だけ書き換えて最後にまとめて保存する
    private static void SetRawValue(OptionItem option, int index)
    {
        if (option.IsSingleValue)
        {
            option.SetValue(index, false);
            return;
        }
        option.AllValues[OptionItem.CurrentPreset] = index;
        option.Refresh();
    }

    public static void Clear()
    {
        presetPanel = null;
        presetNameText = null;
        descriptionText = null;
        ruleTitleText = null;
        scrollUpMark = scrollDownMark = null;
        listButtons.Clear();
        runButton = ruleTeamButton = ruleEachButton = null;
        pendingAction = -1;
    }
}
