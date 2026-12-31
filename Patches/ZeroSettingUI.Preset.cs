using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using TownOfHostZero.Modules;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Templates;
using UnityEngine;

namespace TownOfHostZero;

/// <summary>
/// プリセット画面 (ルーム設定の一番上のタブ)
/// 上: プリセット 1〜5 の切り替え  その下: 見方の切り替え
///   おすすめルール … 闇鍋・人狼モードなどをカードから選んで実行
///   陣営ごと     … 陣営ごとに、オンの役職の数と「全部オン/全部オフ」
///   いまの設定   … 今のプリセットで出る役職の一覧
///   表示・リセット … ネタ役・バニラ役の表示と、役職のリセット
/// </summary>
public static partial class ZeroSettingUI
{
    private static GameObject presetPanel;
    private static readonly Color32 SelectedColor = new(90, 240, 255, 255);
    private static readonly Color32 OnColor = new(40, 225, 160, 255);
    private static readonly Color32 OnHoverColor = new(120, 255, 205, 255);
    private const float ConfirmSeconds = 4f;

    private enum PresetView { Rules, Teams, Summary, Others, Share }
    private static readonly string[] ViewLabels = { "おすすめ", "陣営ごと", "いまの設定", "表示・リセット", "共有・コピー" };
    private static PresetView currentView = PresetView.Rules;

    private static readonly List<SimpleButton> slotButtons = new();
    private static readonly List<SimpleButton> viewButtons = new();
    private static GameObject actionRoot, teamRoot, summaryRoot;

    /******** カード (おすすめルール・表示・リセット) ********/
    private static readonly int[] RuleItems = { ChaosIndex, ChaosAddonIndex, ZeroChaosIndex, JokeChaosIndex, DesignatedMixIndex, WerewolfIndex, BrawlIndex };
    private static readonly int[] OtherItems = { JokeToggleIndex, VanillaToggleIndex, ResetActionIndex };
    private static readonly Dictionary<int, (SimpleButton button, TextMeshPro badge)> cards = new();
    private static int selectedRule = ChaosIndex, selectedOther = JokeToggleIndex;
    private static int SelectedAction => currentView == PresetView.Others ? selectedOther : selectedRule;
    private const float CardX0 = -2.33f, CardStepX = 1.56f, CardY0 = 0.3f, CardStepY = 0.68f;
    private static readonly Vector2 CardSize = new(1.5f, 0.6f);
    private const float RightX = 1.68f;
    private static TextMeshPro descriptionText, descriptionTitle, ruleTitleText;
    private static SpriteRenderer descriptionAccent;
    private static SimpleButton runButton, ruleTeamButton, ruleEachButton, presetUndoButton;

    /// <summary>カードの右上に出すオン/オフ</summary>
    private static string BadgeFor(int index) => index switch
    {
        DesignatedMixIndex => DesignatedMix.Active ? "<color=#7dffa8>オン</color>" : "",
        WerewolfIndex => WerewolfMode.Active ? "<color=#7dffa8>オン</color>" : "",
        BrawlIndex => BrawlMode.Active ? "<color=#7dffa8>オン</color>" : "",
        JokeToggleIndex => JokeRoles.Visible ? "<color=#7dffa8>表示</color>" : "<color=#8ccfff>非表示</color>",
        VanillaToggleIndex => VanillaRoles.Visible ? "<color=#7dffa8>表示</color>" : "<color=#8ccfff>非表示</color>",
        _ => "",
    };
    /// <summary>右側に出す説明</summary>
    private static string DescriptionFor(int index) => index switch
    {
        ChaosIndex => "<b>闇鍋</b>\n\nすべての役職を 出現率100%・最大1人 にします(属性は変えません)。\n\n<color=#8ccfff>押すと確認が出ます。</color>",
        ChaosAddonIndex => "<b>属性入り闇鍋</b>\n\nすべての役職と属性を 出現率100%・最大1人 にします。\n\n<color=#8ccfff>押すと確認が出ます。</color>",
        ZeroChaosIndex => "<b>Zero闇鍋</b>\n\nTOH_Zero で追加した役職だけを 100%・最大1人 にして、ほかはすべて 0% にします。\n\n<color=#8ccfff>押すと確認が出ます。</color>",
        JokeChaosIndex => "<b>ネタ役闇鍋</b>\n\nネタ役だけを 100%・最大1人 にして、ほかはすべて 0% にします(ネタ役は表示になります)。\n\n<color=#8ccfff>押すと確認が出ます。</color>",
        DesignatedMixIndex => "<b>指定闇鍋</b>\n\n役職を全部リセットして、全員が「/add 役職名」で好きな役職を入れられるようにします。\nもう一度押すと終わります(入った役職は残ります)。\n始める前の役職には「元に戻す」で戻せます。",
        WerewolfIndex => "<b>人狼モード</b>\n\nタスクターンが無く、会議だけで進むモードです。会議が終わると夜に選ばれた人が死に、すぐ次の会議になります。\nインポスターは「自投票 → 投票」でキルする人を選びます。",
        BrawlIndex => "<b>大乱闘モード</b>\n\n全員が乱闘者になって戦うモードです。キルされてもランダムな場所で生き返り、会議はありません。\nルール(ストック制・タイム制)などの細かい設定は、オンにすると MOD の設定に出ます。\n人狼モードとは一緒に使えません。",
        JokeToggleIndex => "<b>ネタ役</b>\n\n表示の時だけ、ネタ役が設定に出て、闇鍋・属性入り闇鍋にも入ります。\n非表示だと出現しません。",
        VanillaToggleIndex => "<b>バニラ役</b>\n\n表示の時だけ、バニラの役職(エンジニアなど)が設定に出て、闇鍋・属性入り闇鍋にも入ります。\n非表示だと出現しません。",
        ResetActionIndex => "<b>役職をリセット</b>\n\nすべての役職と属性を 0% にします。\n\n<color=#ff8080>押すと確認が出ます。</color>",
        _ => "",
    };
    private static string RunLabelFor(int index) => index switch
    {
        DesignatedMixIndex => DesignatedMix.Active ? "指定闇鍋をやめる" : "指定闇鍋にする",
        WerewolfIndex => WerewolfMode.Active ? "人狼モードをやめる" : "人狼モードにする",
        BrawlIndex => BrawlMode.Active ? "大乱闘モードをやめる" : "大乱闘モードにする",
        JokeToggleIndex => JokeRoles.Visible ? "非表示にする" : "表示にする",
        VanillaToggleIndex => VanillaRoles.Visible ? "非表示にする" : "表示にする",
        _ => "実行",
    };
    /// <summary>押したらすぐ切り替える項目(確認なし)</summary>
    private static bool IsToggle(int index) => index is JokeToggleIndex or VanillaToggleIndex or WerewolfIndex or BrawlIndex;

    /******** 陣営ごと ********/
    private static readonly TabGroup[] TeamTabs = { TabGroup.ImpostorRoles, TabGroup.MadmateRoles, TabGroup.CrewmateRoles, TabGroup.NeutralRoles, TabGroup.UnitRoles, TabGroup.Addons };
    private static string TeamColor(TabGroup tab) => tab switch
    {
        TabGroup.ImpostorRoles => "#ff4d4d",
        TabGroup.MadmateRoles => "#ff8c5a",
        TabGroup.CrewmateRoles => "#8cffff",
        TabGroup.NeutralRoles => "#ffb84d",
        TabGroup.UnitRoles => "#c9a0ff",
        _ => "#a8ff8c",
    };
    private class TeamRow
    {
        public TabGroup Tab;
        public TextMeshPro Count, Bar;
        public SimpleButton On, Off;
    }
    private static readonly List<TeamRow> teamRows = new();
    private const float TeamY0 = 0.4f, TeamStepY = 0.42f;

    /******** いまの設定 ********/
    private static TextMeshPro summaryText, summaryPageText;
    private static int summaryPage = 1;

    /// <summary>確認待ちのボタン (4 秒以内にもう一度押すと実行)</summary>
    private static string pendingKey;
    private static float pendingTime;
    private static bool ConfirmTwice(string key)
    {
        if (pendingKey == key && Time.time - pendingTime <= ConfirmSeconds)
        {
            pendingKey = null;
            return true;
        }
        pendingKey = key;
        pendingTime = Time.time;
        return false;
    }

    public static void CreatePresetPanel(GameSettingMenu menu)
    {
        Clear();
        presetPanel = new GameObject("ZeroPresetPanel");
        presetPanel.layer = menu.gameObject.layer;
        presetPanel.transform.SetParent(menu.transform, false);
        presetPanel.transform.localPosition = PresetPanelPos;
        var parent = presetPanel.transform;

        // 上: プリセット 1〜5
        var caption = TMPTemplate.Create("PresetCaption", "<b>プリセット</b>　<color=#8ccfff>押して切り替え</color>", Color.white, 2.0f, TextAlignmentOptions.Left, true, parent);
        caption.rectTransform.sizeDelta = new Vector2(6f, 0.3f);
        caption.transform.localPosition = new Vector3(0f, 2.05f, 0f);
        presetUndoButton = new SimpleButton(parent, "PresetUndo", new Vector3(2.45f, 2.05f, 0f), ButtonColor, ButtonHoverColor, (Action)Undo, "元に戻す");
        presetUndoButton.Scale = new Vector2(1.0f, 0.4f);
        presetUndoButton.FontSize = 1.7f;
        for (int i = 0; i < OptionItem.NumPresets; i++)
        {
            int slot = i;
            var b = new SimpleButton(parent, $"PresetSlot{i}", new Vector3(-2.4f + 1.2f * i, 1.62f, 0f), ButtonColor, ButtonHoverColor, (Action)(() => SwitchPresetTo(slot)), "");
            b.Scale = new Vector2(1.14f, 0.46f);
            b.FontSize = 1.9f;
            b.Label.enableWordWrapping = false;
            b.Label.overflowMode = TextOverflowModes.Ellipsis;
            b.Label.rectTransform.sizeDelta = new Vector2(1.05f, 0.44f);
            slotButtons.Add(b);
            AddPlate(b);
        }
        // プリセット 1〜5 を 1 本の帯にまとめる (この中から 1 つを選ぶ)
        Frame(parent, "PresetSlotBar", new Vector3(0f, 1.62f, 0.1f), new Vector2(6.16f, 0.56f), new Color(0.02f, 0.05f, 0.11f, 0.85f), new Color(0.35f, 0.8f, 1f, 0.35f));

        // 見方の切り替え
        for (int i = 0; i < ViewLabels.Length; i++)
        {
            var view = (PresetView)i;
            var b = new SimpleButton(parent, $"PresetView{i}", new Vector3(-2.44f + 1.22f * i, 1.0f, 0f), ButtonColor, ButtonHoverColor, (Action)(() => SetView(view)), ViewLabels[i]);
            b.Scale = new Vector2(1.18f, 0.42f);
            b.FontSize = 2.0f;
            b.Label.enableWordWrapping = false;
            b.Label.rectTransform.sizeDelta = new Vector2(1.1f, 0.44f);
            b.Label.enableAutoSizing = true;
            b.Label.fontSizeMin = 1.3f;
            b.Label.fontSizeMax = 2.0f;
            viewButtons.Add(b);
            AddPlate(b, accent: 1);
        }
        // タブの下の大きな枠 (タブで中身が切り替わる)
        Frame(parent, "PresetViewArea", new Vector3(0.05f, -0.79f, 0.1f), new Vector2(6.75f, 3.14f), new Color(0.02f, 0.05f, 0.11f, 0.55f), new Color(0.35f, 0.8f, 1f, 0.45f));

        actionRoot = NewRoot("PresetActions");
        teamRoot = NewRoot("PresetTeams");
        summaryRoot = NewRoot("PresetSummary");
        CreateActionView();
        CreateTeamView();
        CreateSummaryView();
        CreateShareView();

        var note = TMPTemplate.Create("PresetNote", "<color=#8ccfff>※変わるのは今選んでいるプリセットだけです</color>", Color.white, 1.55f, TextAlignmentOptions.Center, true, parent);
        note.transform.localPosition = new Vector3(0f, -2.45f, 0f);

        PlateRest(presetPanel);
        FixRenderers(presetPanel);
        UpdatePresetPanel();
        presetPanel.SetActive(false);
    }

    private static GameObject NewRoot(string name)
    {
        var obj = new GameObject(name);
        obj.layer = presetPanel.layer;
        obj.transform.SetParent(presetPanel.transform, false);
        return obj;
    }

    private static void CreateActionView()
    {
        var parent = actionRoot.transform;
        foreach (var index in RuleItems) CreateCard(parent, index);
        foreach (var index in OtherItems) CreateCard(parent, index);

        // 説明: 暗い板 + 左の色の線 + 見出し + 区切りの線 + 本文 (上の端 0.7・下の端 -0.8)
        Frame(parent, "DescriptionFrame", new Vector3(RightX, -0.05f, 0f), new Vector2(3.2f, 1.5f), new Color(0.03f, 0.07f, 0.15f, 0.93f), new Color(0.35f, 0.8f, 1f, 0.25f));
        descriptionAccent = Frame(parent, "DescriptionAccent", new Vector3(RightX - 1.52f, -0.05f, -0.1f), new Vector2(0.05f, 1.26f), PlateCyan).transform.Find("Fill")?.GetComponent<SpriteRenderer>();
        Frame(parent, "DescriptionLine", new Vector3(RightX + 0.06f, 0.24f, -0.1f), new Vector2(2.85f, 0.02f), new Color(0.35f, 0.8f, 1f, 0.3f));
        descriptionTitle = TMPTemplate.Create("PresetDescriptionTitle", "", Color.white, 2.1f, TextAlignmentOptions.Left, true, parent);
        descriptionTitle.enableWordWrapping = false;
        descriptionTitle.rectTransform.sizeDelta = new Vector2(2.85f, 0.36f);
        descriptionTitle.transform.localPosition = new Vector3(RightX + 0.06f, 0.46f, 0f);
        descriptionText = TMPTemplate.Create("PresetDescription", "", Color.white, 1.7f, TextAlignmentOptions.TopLeft, true, parent);
        descriptionText.enableWordWrapping = true;
        descriptionText.rectTransform.sizeDelta = new Vector2(2.85f, 0.9f);
        descriptionText.transform.localPosition = new Vector3(RightX + 0.06f, -0.29f, 0f);
        descriptionText.enableAutoSizing = true;
        descriptionText.fontSizeMin = 1.3f;
        descriptionText.fontSizeMax = 1.9f;

        // 人狼モードの時だけ: キルの決まりの見出しと 2 つのボタン(説明の下・実行ボタンの上)
        ruleTitleText = TMPTemplate.Create("WerewolfRuleTitle", "<color=#ffd84d>インポスターのキル</color>", Color.white, 1.7f, TextAlignmentOptions.Left, true, parent);
        ruleTitleText.enableWordWrapping = false;
        ruleTitleText.rectTransform.sizeDelta = new Vector2(3.0f, 0.3f);
        ruleTitleText.transform.localPosition = new Vector3(RightX, -0.88f, 0f);
        ruleTeamButton = new SimpleButton(parent, "WerewolfRuleTeam", new Vector3(RightX, -1.22f, 0f), ButtonColor, ButtonHoverColor,
            (Action)(() => { RecordUndo("人狼モードのキル"); WerewolfMode.SetTeamKill(true); UpdatePresetPanel(); }), "");
        ruleEachButton = new SimpleButton(parent, "WerewolfRuleEach", new Vector3(RightX, -1.62f, 0f), ButtonColor, ButtonHoverColor,
            (Action)(() => { RecordUndo("人狼モードのキル"); WerewolfMode.SetTeamKill(false); UpdatePresetPanel(); }), "");
        foreach (var b in new[] { ruleTeamButton, ruleEachButton })
        {
            b.Scale = new Vector2(3.0f, 0.38f);
            b.FontSize = 1.8f;
            // ●/○ の位置がそろうように、文字は左寄せにする
            b.Label.horizontalAlignment = HorizontalAlignmentOptions.Left;
            b.Label.enableWordWrapping = false;
            b.Label.rectTransform.sizeDelta = new Vector2(2.7f, 0.36f);
        }

        runButton = new SimpleButton(parent, "PresetRun", new Vector3(RightX, -2.02f, 0f), ButtonColor, ButtonHoverColor, (Action)OnRunClicked, "実行");
        runButton.Scale = new Vector2(2.6f, 0.48f);
        runButton.FontSize = 2.4f;
        AddPlate(runButton);
        AddPlate(ruleTeamButton);
        AddPlate(ruleEachButton);
    }

    private static void CreateCard(Transform parent, int index)
    {
        bool danger = index == ResetActionIndex;
        var b = new SimpleButton(parent, $"PresetCard{index}", Vector3.zero,
            danger ? DangerColor : ButtonColor, danger ? DangerHoverColor : ButtonHoverColor,
            (Action)(() => SelectCard(index)), actionLabels[index]);
        b.Scale = CardSize;
        b.FontSize = 2.0f;
        b.Label.enableWordWrapping = false;
        var badge = TMPTemplate.Create("Badge", "", Color.white, 1.55f, TextAlignmentOptions.Right, true, b.Button.transform);
        badge.rectTransform.sizeDelta = new Vector2(0.8f, 0.25f);
        badge.transform.localPosition = new Vector3(0.3f, 0.28f, -0.1f);
        cards[index] = (b, badge);
        AddPlate(b, accent: 2);
    }

    private static void CreateTeamView()
    {
        var parent = teamRoot.transform;
        for (int i = 0; i < TeamTabs.Length; i++)
        {
            var tab = TeamTabs[i];
            float y = TeamY0 - TeamStepY * i;
            // 陣営ごとの行を、色を互い違いにした帯で分ける
            Frame(parent, $"TeamRowBg{i}", new Vector3(0.1f, y, 0f), new Vector2(6.5f, 0.4f), i % 2 == 0 ? FrameRowFill : FrameRowAltFill);
            var name = TMPTemplate.Create($"TeamName{i}", $"<b><color={TeamColor(tab)}>{GetTabName(tab)}</color></b>", Color.white, 2.2f, TextAlignmentOptions.Left, true, parent);
            name.enableWordWrapping = false;
            name.rectTransform.sizeDelta = new Vector2(1.9f, 0.4f);
            name.transform.localPosition = new Vector3(-2.05f, y, 0f);
            var row = new TeamRow { Tab = tab };
            row.Count = TMPTemplate.Create($"TeamCount{i}", "", Color.white, 2.0f, TextAlignmentOptions.Center, true, parent);
            row.Count.rectTransform.sizeDelta = new Vector2(0.9f, 0.4f);
            row.Count.transform.localPosition = new Vector3(-0.5f, y, 0f);
            row.Bar = TMPTemplate.Create($"TeamBar{i}", "", Color.white, 1.6f, TextAlignmentOptions.Left, true, parent);
            row.Bar.enableWordWrapping = false;
            row.Bar.rectTransform.sizeDelta = new Vector2(1.3f, 0.4f);
            row.Bar.transform.localPosition = new Vector3(0.65f, y, 0f);
            row.On = new SimpleButton(parent, $"TeamOn{i}", new Vector3(1.85f, y, 0f), OnColor, OnHoverColor, (Action)(() => OnTeamClicked(row, true)), "全部オン");
            row.Off = new SimpleButton(parent, $"TeamOff{i}", new Vector3(2.8f, y, 0f), DangerColor, DangerHoverColor, (Action)(() => OnTeamClicked(row, false)), "全部オフ");
            foreach (var b in new[] { row.On, row.Off })
            {
                b.Scale = new Vector2(0.9f, 0.36f);
                b.FontSize = 1.7f;
                b.Label.enableWordWrapping = false;
            }
            teamRows.Add(row);
        }
        var hint = TMPTemplate.Create("TeamHint", "<color=#8ccfff>オン = 出現率100%・最大1人　オフ = 0%　(押すと確認が出ます)</color>", Color.white, 1.6f, TextAlignmentOptions.Center, true, parent);
        hint.transform.localPosition = new Vector3(0f, -2.08f, 0f);
    }

    private static void CreateSummaryView()
    {
        var parent = summaryRoot.transform;
        Frame(parent, "SummaryFrame", new Vector3(0.05f, -0.66f, 0f), new Vector2(6.45f, 2.8f), FrameFill, FrameBorder);
        summaryText = TMPTemplate.Create("SummaryText", "", Color.white, 1.75f, TextAlignmentOptions.TopLeft, true, parent);
        summaryText.enableWordWrapping = true;
        summaryText.overflowMode = TextOverflowModes.Page;
        summaryText.rectTransform.sizeDelta = new Vector2(6.1f, 2.6f);
        summaryText.transform.localPosition = new Vector3(0.05f, -0.66f, 0f); // 上の端は 0.64
        var prev = new SimpleButton(parent, "SummaryPrev", new Vector3(1.7f, -2.18f, 0f), ButtonColor, ButtonHoverColor, (Action)(() => ChangeSummaryPage(-1)), "▲");
        var next = new SimpleButton(parent, "SummaryNext", new Vector3(2.8f, -2.18f, 0f), ButtonColor, ButtonHoverColor, (Action)(() => ChangeSummaryPage(1)), "▼");
        foreach (var b in new[] { prev, next })
        {
            b.Scale = new Vector2(0.4f, 0.32f);
            b.FontSize = 1.4f;
        }
        summaryPageText = TMPTemplate.Create("SummaryPage", "", new Color(0.62f, 0.72f, 0.88f), 1.3f, TextAlignmentOptions.Center, true, parent);
        summaryPageText.transform.localPosition = new Vector3(2.25f, -2.18f, 0f);
        var hint = TMPTemplate.Create("SummaryHint", "<color=#8ccfff>マウスのホイールでもページを送れます</color>", Color.white, 1.35f, TextAlignmentOptions.Left, true, parent);
        hint.rectTransform.sizeDelta = new Vector2(4f, 0.3f);
        hint.transform.localPosition = new Vector3(-1.1f, -2.18f, 0f);
    }

    public static void SetPresetPanelActive(bool active)
    {
        if (presetPanel == null) return;
        presetPanel.SetActive(active);
        if (active) UpdatePresetPanel();
    }

    private static void SetView(PresetView view)
    {
        currentView = view;
        summaryPage = 1;
        UpdatePresetPanel();
    }

    private static void SelectCard(int index)
    {
        if (currentView == PresetView.Others) selectedOther = index;
        else selectedRule = index;
        UpdatePresetPanel();
    }

    private static void SwitchPresetTo(int slot)
    {
        if (!OptionItem.FastOptions.TryGetValue(OptionItem.PresetId, out var preset)) return;
        if (preset.GetValue() == slot) return;
        preset.SetValue(slot);
        GameSettingMenuPatch.NotifyPresetChanged();
        GameOptionsMenuPatch.RefreshChildSettings();
        UpdatePresetPanel();
    }

    private static string PresetName(int slot)
    {
        var entry = slot switch { 0 => Main.Preset1, 1 => Main.Preset2, 2 => Main.Preset3, 3 => Main.Preset4, _ => Main.Preset5 };
        return entry.Value == (string)entry.DefaultValue ? Translator.GetString($"Preset_{slot + 1}") : entry.Value;
    }

    private static void UpdatePresetPanel()
    {
        if (presetPanel == null) return;
        pendingKey = null;
        PaintUndoButton(presetUndoButton);
        for (int i = 0; i < slotButtons.Count; i++)
        {
            var b = slotButtons[i];
            if (SimpleButton.IsNullOrDestroyed(b)) continue;
            bool current = OptionItem.CurrentPreset == i;
            b.Label.text = current ? $"<b><color=#0b1830>{PresetName(i)}</color></b>" : $"<color=#c8d6ec>{PresetName(i)}</color>";
            b.NormalSprite.color = current ? SelectedColor : ButtonColor;
            PaintSlot(b, current);
        }
        for (int i = 0; i < viewButtons.Count; i++)
        {
            var b = viewButtons[i];
            if (SimpleButton.IsNullOrDestroyed(b)) continue;
            bool current = (int)currentView == i;
            b.Label.text = current ? $"<b><color=#ffd84d>{ViewLabels[i]}</color></b>" : $"<color=#8ca6c8>{ViewLabels[i]}</color>";
            b.NormalSprite.color = current ? SelectedColor : ButtonColor;
            PaintTab(b, current);
        }
        bool actions = currentView is PresetView.Rules or PresetView.Others;
        actionRoot?.SetActive(actions);
        teamRoot?.SetActive(currentView == PresetView.Teams);
        summaryRoot?.SetActive(currentView == PresetView.Summary);
        shareRoot?.SetActive(currentView == PresetView.Share);
        if (actions) UpdateActionView();
        else if (currentView == PresetView.Teams) UpdateTeamView();
        else if (currentView == PresetView.Share) UpdateShareView();
        else UpdateSummaryView();
    }

    private static void UpdateActionView()
    {
        var items = currentView == PresetView.Others ? OtherItems : RuleItems;
        foreach (var (index, (button, badge)) in cards)
        {
            if (SimpleButton.IsNullOrDestroyed(button)) continue;
            int k = Array.IndexOf(items, index);
            button.Button.gameObject.SetActive(k >= 0);
            if (k < 0) continue;
            button.Button.transform.localPosition = new Vector3(CardX0 + CardStepX * (k % 2), CardY0 - CardStepY * (k / 2), 0f);
            bool danger = index == ResetActionIndex;
            button.NormalSprite.color = index == SelectedAction ? SelectedColor : danger ? DangerColor : ButtonColor;
            PaintCard(button, index == SelectedAction, danger);
            badge.text = BadgeFor(index);
        }
        int selected = SelectedAction;
        if (descriptionText != null)
        {
            // 「<b>見出し</b>\n\n本文」を、見出しと本文に分けて出す
            var desc = DescriptionFor(selected);
            int cut = desc.IndexOf("\n\n", StringComparison.Ordinal);
            string title = cut < 0 ? "" : desc[..cut].Replace("<b>", "").Replace("</b>", "");
            string body = cut < 0 ? desc : desc[(cut + 2)..];
            bool dangerSel = selected == ResetActionIndex;
            if (descriptionTitle != null) descriptionTitle.text = $"<b><color={(dangerSel ? "#ff8a8a" : "#5ff2ff")}>{title}</color></b>";
            descriptionText.text = body;
            if (descriptionAccent != null) descriptionAccent.color = dangerSel ? PlateDangerOnBorder : PlateCyan;
        }
        bool werewolf = selected == WerewolfIndex;
        if (ruleTitleText != null) ruleTitleText.gameObject.SetActive(werewolf);
        foreach (var (button, team) in new[] { (ruleTeamButton, true), (ruleEachButton, false) })
        {
            if (SimpleButton.IsNullOrDestroyed(button)) continue;
            button.Button.gameObject.SetActive(werewolf);
            bool on = WerewolfMode.TeamKill == team;
            button.Label.text = (on ? "<color=#7dffa8>● </color>" : "○ ") + Translator.GetString(team ? "WerewolfKillTeam" : "WerewolfKillEach");
            button.NormalSprite.color = on ? SelectedColor : ButtonColor;
            Paint(button, on ? PlateOnFill : PlateIdleFill, on ? PlateOnBorder : PlateIdleBorder);
        }
        if (!SimpleButton.IsNullOrDestroyed(runButton))
        {
            runButton.Label.text = RunLabelFor(selected);
            bool danger = selected == ResetActionIndex;
            runButton.NormalSprite.color = danger ? DangerColor : ButtonColor;
            runButton.HoverSprite.color = danger ? DangerHoverColor : ButtonHoverColor;
            runButton.Label.text = $"<b>{runButton.Label.text}</b>";
            PaintRun(runButton, danger);
        }
    }

    /// <summary>今のモードで出せる役職か (ネタ役・バニラ役が非表示・人狼モードで使えない役職は数えない)</summary>
    private static bool IsUsable(CustomRoles role, OptionItem spawn)
        => !JokeRoles.IsDisabled(role) && !VanillaRoles.IsDisabled(role) && !WerewolfMode.IsDisabled(role) && !spawn.IsHiddenOn(Options.CurrentGameMode);

    private static (int on, int total) CountTab(TabGroup tab)
    {
        int on = 0, total = 0;
        foreach (var (role, spawn) in Options.CustomRoleSpawnChances)
        {
            if (spawn == null || spawn.Tab != tab || !IsUsable(role, spawn)) continue;
            total++;
            if (spawn.GetInt() > 0) on++;
        }
        return (on, total);
    }

    private static void UpdateTeamView()
    {
        foreach (var row in teamRows)
        {
            var (on, total) = CountTab(row.Tab);
            row.Count.text = $"<b>{on}</b><color=#8ccfff> / {total}</color>";
            int filled = total == 0 ? 0 : Mathf.RoundToInt(10f * on / total);
            if (on > 0 && filled == 0) filled = 1;
            row.Bar.text = $"<color={TeamColor(row.Tab)}>{new string('■', filled)}</color><color=#2a3550>{new string('■', 10 - filled)}</color>";
            if (!SimpleButton.IsNullOrDestroyed(row.On)) row.On.Label.text = "全部オン";
            if (!SimpleButton.IsNullOrDestroyed(row.Off)) row.Off.Label.text = "全部オフ";
        }
    }

    private static void OnTeamClicked(TeamRow row, bool on)
    {
        var button = on ? row.On : row.Off;
        if (!ConfirmTwice($"team{row.Tab}{on}"))
        {
            UpdateTeamView();
            button.Label.text = "<color=#ffd84d>もう一度</color>";
            return;
        }
        RecordUndo($"{row.Tab} を全部{(on ? "オン" : "オフ")}");
        SetAllRoles(includeRoles: true, includeAddons: true, on: on, onlyTab: row.Tab);
        UpdateTeamView();
        button.Label.text = "<color=#7dffa8>完了！</color>";
    }

    private static void UpdateSummaryView()
    {
        if (summaryText == null) return;
        var sb = new StringBuilder();
        var states = new List<string>();
        if (WerewolfMode.Active) states.Add("<color=#ffd84d>人狼モード</color>");
        if (BrawlMode.Active) states.Add("<color=#ffd84d>大乱闘モード</color>");
        if (DesignatedMix.Active) states.Add("<color=#ffd84d>指定闇鍋</color>");
        states.Add(JokeRoles.Visible ? "ネタ役 表示" : "ネタ役 非表示");
        states.Add(VanillaRoles.Visible ? "バニラ役 表示" : "バニラ役 非表示");
        sb.Append("<color=#8ccfff>").Append(string.Join("　/　", states)).Append("</color>\n");
        int all = 0;
        foreach (var tab in TeamTabs)
        {
            var names = new List<string>();
            foreach (var (role, spawn) in Options.CustomRoleSpawnChances)
            {
                if (spawn == null || spawn.Tab != tab || !IsUsable(role, spawn)) continue;
                int chance = spawn.GetInt();
                if (chance <= 0) continue;
                var name = Utils.ColorString(Utils.GetRoleColor(role), Utils.GetRoleName(role));
                int count = Options.CustomRoleCounts.TryGetValue(role, out var c) ? c.GetInt() : 1;
                if (count > 1) name += $"<size=80%>×{count}</size>";
                if (chance < 100) name += $"<size=80%><color=#8ccfff>({chance}%)</color></size>";
                names.Add(name);
            }
            all += names.Count;
            sb.Append($"\n<b><color={TeamColor(tab)}>■ {GetTabName(tab)}</color></b> <color=#8ccfff>{names.Count}</color>\n");
            sb.Append(names.Count == 0 ? "<color=#5d6c8a>なし</color>" : string.Join("、", names)).Append('\n');
        }
        summaryText.text = $"<b>出る役職・属性 {all} 個</b>　" + sb;
        summaryText.ForceMeshUpdate();
        int pages = Mathf.Max(1, summaryText.textInfo.pageCount);
        summaryPage = Mathf.Clamp(summaryPage, 1, pages);
        summaryText.pageToDisplay = summaryPage;
        if (summaryPageText != null) summaryPageText.text = $"{summaryPage} / {pages}";
    }

    private static void ChangeSummaryPage(int delta)
    {
        summaryPage += delta;
        UpdateSummaryView();
    }

    /// <summary>「いまの設定」が出ている間、マウスのホイールでページを送る</summary>
    [HarmonyLib.HarmonyPatch(typeof(ModManager), nameof(ModManager.LateUpdate))]
    private static class PresetScrollPatch
    {
        public static void Postfix()
        {
            try
            {
                if (presetPanel == null || !presetPanel.activeInHierarchy || currentView != PresetView.Summary) return;
                var wheel = Input.mouseScrollDelta.y;
                if (Mathf.Abs(wheel) < 0.01f) return;
                ChangeSummaryPage(wheel > 0 ? -1 : 1);
            }
            catch (Exception ex) { Logger.Exception(ex, "ZeroSettingUI"); }
        }
    }

    private static void OnRunClicked()
    {
        int index = SelectedAction;
        // ネタ役・バニラ役・人狼モードは押したらすぐ切り替える
        if (IsToggle(index))
        {
            RecordUndo(actionLabels[index]);
            switch (index)
            {
                case JokeToggleIndex: JokeRoles.SetVisible(!JokeRoles.Visible); break;
                case VanillaToggleIndex: VanillaRoles.SetVisible(!VanillaRoles.Visible); break;
                case WerewolfIndex: WerewolfMode.SetActive(!WerewolfMode.Active); if (WerewolfMode.Active) BrawlMode.SetActive(false); break;
                case BrawlIndex: BrawlMode.SetActive(!BrawlMode.Active); if (BrawlMode.Active) WerewolfMode.SetActive(false); break; // 人狼モードとは一緒に使えない
            }
            OptionSaver.Save();
            GameOptionsMenuPatch.RefreshChildSettings();
            UpdatePresetPanel();
            return;
        }
        // 誤操作防止: 4秒以内にもう一度押したら実行
        if (ConfirmTwice($"run{index}"))
        {
            // 指定闇鍋は、始める時に DesignatedMix.TurnOn が覚える
            if (index != DesignatedMixIndex) RecordUndo(actionLabels[index]);
            RunAction(index);
            UpdatePresetPanel();
            if (index != DesignatedMixIndex && !SimpleButton.IsNullOrDestroyed(runButton))
                runButton.Label.text = "<color=#7dffa8>完了！</color>";
            return;
        }
        var key = pendingKey;
        UpdatePresetPanel();
        pendingKey = key;
        if (!SimpleButton.IsNullOrDestroyed(runButton)) runButton.Label.text = "<color=#ffd84d>もう一度押すと実行</color>";
    }

    public static void Clear()
    {
        presetPanel = actionRoot = teamRoot = summaryRoot = null;
        descriptionText = descriptionTitle = ruleTitleText = summaryText = summaryPageText = null;
        descriptionAccent = null;
        ClearPlates();
        runButton = ruleTeamButton = ruleEachButton = presetUndoButton = null;
        slotButtons.Clear();
        viewButtons.Clear();
        ClearShareView();
        cards.Clear();
        teamRows.Clear();
        pendingKey = null;
        ClearOptionPanel();
    }
}
