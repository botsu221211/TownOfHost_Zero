using System;
using System.Collections.Generic;
using TMPro;
using TownOfHostZero.Modules;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Templates;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TownOfHostZero;

/// <summary>
/// TOH_Zero 用のルーム設定画面の見た目(左メニュー・ヘッダー・プリセット画面)
/// 位置や大きさは下の「レイアウト調整用」の定数でまとめて調整できる
/// </summary>
public static partial class ZeroSettingUI
{
    // ==== レイアウト調整用 ====
    // 左メニューのボタン (GameSettingMenu 内の座標)
    public const float TabX = -3.94f;
    public const float TabTopY = 1.58f;
    public const float TabStepY = 0.44f;
    private static readonly Vector2 TabColliderSize = new(2.24f, 0.4f);
    private const float TabPpu = 250f; // 560x100px → 2.24x0.4
    // 左上のロゴ
    private static readonly Vector3 HeaderLogoPos = new(-3.94f, 2.09f, -10f); // 手前に出す (後ろの部品で文字が欠けた)
    private const float HeaderLogoPpu = 310f; // 560x190px → 1.81x0.61
    // 宇宙の背景 (1600x820px → 10x5.1。パネルの大きさに合わせる)
    private static readonly Vector2 SpaceBgPos = new(-0.03f, -0.155f);
    private const float SpaceBgPpu = 160f;
    // パネルの色
    private static readonly Color PanelColor = new(0.02f, 0.04f, 0.09f, 1f);
    private static readonly Color LeftSideColor = new(0.01f, 0.02f, 0.05f, 1f);
    // プリセット画面 (GameSettingMenu 内の座標)
    private static readonly Vector3 PresetPanelPos = new(0.9f, 0f, -5f);
    // ボタンの色は「光る縁の色」(中は自動で暗くなる。ZeroSettingUI.Neon.cs)
    private static readonly Color32 ButtonColor = new(50, 150, 215, 255);
    private static readonly Color32 ButtonHoverColor = new(110, 225, 255, 255);
    private static readonly Color32 DangerColor = new(215, 55, 95, 255);
    private static readonly Color32 DangerHoverColor = new(255, 105, 140, 255);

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
        // Utils.LoadSprite は形に沿って切り抜く (Tight) ので、ロゴの細い文字 (ROOM の O) が欠けた。四角のまま (FullRect) 読む
        Sprite sprite = null;
        try
        {
            var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream($"TownOfHost_Zero.Resources.{file}");
            using var ms = new System.IO.MemoryStream();
            stream.CopyTo(ms);
            var texture = new Texture2D(1, 1, TextureFormat.ARGB32, false);
            ImageConversion.LoadImage(texture, ms.ToArray());
            sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect);
            sprite.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
        }
        catch (Exception ex) { Logger.Exception(ex, "ZeroSettingUI.LoadSprite"); }
        spriteCache[key] = sprite;
        return sprite;
    }

    /// <summary>角の丸い四角 (白。SpriteRenderer の色で塗り、Sliced で好きな大きさに伸ばす)</summary>
    private static Sprite roundSprite;
    public static Sprite RoundSprite()
    {
        if (roundSprite != null) return roundSprite;
        try
        {
            var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("TownOfHost_Zero.Resources.UI_Round.png");
            using var ms = new System.IO.MemoryStream();
            stream.CopyTo(ms);
            var texture = new Texture2D(1, 1, TextureFormat.ARGB32, false);
            ImageConversion.LoadImage(texture, ms.ToArray());
            roundSprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 160f, 0, SpriteMeshType.FullRect, new Vector4(20, 20, 20, 20));
            roundSprite.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
        }
        catch (Exception ex) { Logger.Exception(ex, "ZeroSettingUI"); }
        return roundSprite;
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

        // 宇宙の背景 (パネルの前・ほかの全部の後ろ)
        if (panel != null)
        {
            var bg = new GameObject("ZeroSpaceBg");
            bg.layer = menu.gameObject.layer;
            bg.transform.SetParent(menu.transform, false);
            bg.transform.localPosition = new Vector3(SpaceBgPos.x, SpaceBgPos.y, panel.transform.localPosition.z - 0.05f);
            var bgRenderer = bg.AddComponent<SpriteRenderer>();
            bgRenderer.sprite = LoadSprite("SettingSpaceBg.jpg", SpaceBgPpu);
            bgRenderer.sortingLayerID = panel.sortingLayerID;
            bgRenderer.sortingOrder = panel.sortingOrder;
            AddNeonDecor(menu, bgRenderer);
        }
    }

    /******** プリセット画面の中身 (画面そのものは ZeroSettingUI.Preset.cs) ********/
    private static readonly string[] actionLabels = { "闇鍋", "属性入り闇鍋", "Zero闇鍋", "ネタ役闇鍋", "指定闇鍋", "ネタ役", "バニラ役", "役職をリセット", "人狼モード", "大乱闘モード" };
    private const int ChaosIndex = 0;
    private const int ChaosAddonIndex = 1;
    private const int ZeroChaosIndex = 2;
    private const int JokeChaosIndex = 3;
    private const int DesignatedMixIndex = 4;
    private const int JokeToggleIndex = 5;
    private const int VanillaToggleIndex = 6;
    private const int ResetActionIndex = 7;
    private const int WerewolfIndex = 8;
    private const int BrawlIndex = 9;
    /// <summary>TOH_Zero で追加した役職(オリジナル・ほかの MOD からの移植の両方。Zero闇鍋の対象)。新しく作ったら追加する</summary>
    public static readonly HashSet<CustomRoles> ZeroOriginalRoles = new()
    {
        CustomRoles.Mimic,
        CustomRoles.HalfKiller,
        CustomRoles.EvilAnt,
        CustomRoles.Frenzy,
        CustomRoles.MadUnknown,
        CustomRoles.WaveCannon, // SuperNewRoles から移植
        CustomRoles.Tank,
        CustomRoles.WaveCannonJackal, // SuperNewRoles から移植
        CustomRoles.MadLaser, // ネタ役(非表示の時は入らない)
        CustomRoles.MadSelfBomber, // ネタ役
        CustomRoles.Blizzard,
        CustomRoles.Krampus,
        CustomRoles.RiftKiller,
        CustomRoles.HateKiller, // TownOfHost_L から移植
        CustomRoles.Thanatophobia,
        CustomRoles.Smasher, // ExtremeRoles から移植
        CustomRoles.Bomber, // ExtremeRoles から移植
        CustomRoles.Ballooner, // TownOfHost-K から移植
        CustomRoles.Ember, // ネタ役
        CustomRoles.Boomerang,
        CustomRoles.RocketLauncher, // SuperNewRoles から移植・ネタ役
        CustomRoles.GingerMan,
        CustomRoles.FriedPotato,
        CustomRoles.MadFriedPotato,
        CustomRoles.SpeedStar,
        CustomRoles.MindReader,
        CustomRoles.Crown,
        CustomRoles.Sophia,
        CustomRoles.Nun,
        CustomRoles.FiveStar,
        CustomRoles.PremiumStar,
        CustomRoles.GoldStar, // ネタ役
        CustomRoles.MasterSheriff, // ネタ役
        CustomRoles.GuardDog, // 人狼ジャッジメントより
        CustomRoles.Santa, // SuperNewRoles から移植
        CustomRoles.Rudolph, // クリスマス役職(1月からネタ役)
        CustomRoles.Bestie,
        CustomRoles.Accuser,
        CustomRoles.Enforcer,
        CustomRoles.ShieldMaster,
        CustomRoles.Insurer,
        CustomRoles.Dynamiter, // ネタ役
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
        CustomRoles.Knockouter,
        CustomRoles.Demiage,
        CustomRoles.Singularity,
        CustomRoles.Archivist,
        CustomRoles.SignalAndCalling,
        CustomRoles.NoLimiter, // ネタ役(非表示の時は入らない)
        CustomRoles.FirstVictim, // ネタ役
        CustomRoles.KillMe, // TownOfHost_L から移植
        CustomRoles.Thief, // ネタ役
    };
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
        list.Add((werewolfOn ? "人狼モードにする" : "人狼モードをやめる", () => { WerewolfMode.SetActive(werewolfOn); if (werewolfOn) BrawlMode.SetActive(false); }));
        bool brawlOn = !BrawlMode.Active;
        list.Add((brawlOn ? "大乱闘モードにする" : "大乱闘モードをやめる", () => { BrawlMode.SetActive(brawlOn); if (brawlOn) WerewolfMode.SetActive(false); }));
        return list;
    }

    /// <summary>ロビー投票で決まったルールを実行した後に、設定画面の表示を更新する</summary>
    public static void AfterVoteApplied()
    {
        GameOptionsMenuPatch.RefreshChildSettings();
        if (presetPanel != null) UpdatePresetPanel();
        RefreshOptionPanel();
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
    /// <param name="onlyTab">指定した時は、その陣営(タブ)の役職だけを変える(ほかは触らない)</param>
    private static void SetAllRoles(bool includeRoles, bool includeAddons, bool on, HashSet<CustomRoles> onlyRoles = null, TabGroup? onlyTab = null)
    {
        foreach (var (role, spawn) in Options.CustomRoleSpawnChances)
        {
            if (spawn == null || spawn.Tab == TabGroup.ModMainSettings) continue;
            if (onlyTab != null && spawn.Tab != onlyTab) continue;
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
}
