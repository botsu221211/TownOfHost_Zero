using System.Collections.Generic;
using System.Linq;

namespace TownOfHostZero;

/// <summary>
/// 設定の「元に戻す」(TOH_Zero だけ)。設定画面・プリセット画面で変える前に、全部の設定の値を覚えておく
/// 戻せるのは同じプリセットの間だけ (プリセットを切り替えたら、そのプリセットで変えた分だけ戻せる)
/// </summary>
public static partial class ZeroSettingUI
{
    private const int UndoMax = 30;
    private class UndoSnapshot
    {
        public int Preset;
        public string Label;
        public int[] Values;
    }
    private static readonly List<UndoSnapshot> undoStack = new();

    /// <summary>設定を変える前に呼ぶ。label は戻した時にログに出す名前</summary>
    public static void RecordUndo(string label)
    {
        var all = OptionItem.AllOptions;
        var values = new int[all.Count];
        for (int i = 0; i < all.Count; i++) values[i] = all[i].GetValue();
        undoStack.Add(new UndoSnapshot { Preset = OptionItem.CurrentPreset, Label = label, Values = values });
        if (undoStack.Count > UndoMax) undoStack.RemoveAt(0);
    }

    private static UndoSnapshot LastUndo()
    {
        for (int i = undoStack.Count - 1; i >= 0; i--)
            if (undoStack[i].Preset == OptionItem.CurrentPreset) return undoStack[i];
        return null;
    }
    public static bool CanUndo => LastUndo() != null;

    public static void Undo()
    {
        var snap = LastUndo();
        if (snap == null) return;
        undoStack.Remove(snap);
        var all = OptionItem.AllOptions;
        int changed = 0;
        for (int i = 0; i < all.Count && i < snap.Values.Length; i++)
        {
            var option = all[i];
            if (option is PresetOptionItem || option.GetValue() == snap.Values[i]) continue;
            option.SetValue(snap.Values[i], false);
            changed++;
        }
        Modules.OptionSaver.Save();
        GameOptionsMenuPatch.RefreshChildSettings();
        if (snap.Label == Modules.DesignatedMix.UndoLabel) Modules.DesignatedMix.OnUndone();
        Logger.Info($"元に戻した: {snap.Label} ({changed}個の設定)", "ZeroSettingUI");
        if (presetPanel != null) UpdatePresetPanel();
        RefreshOptionPanel();
    }

    /// <summary>Ctrl+Delete: 4 秒以内に 2 回押したら、今のプリセットの設定を全部初めの値にする(ロビーだけ)</summary>
    public static void ResetAllByKey()
    {
        if (!GameStates.IsLobby)
        {
            Logger.SendInGame("設定の初期化はロビーでだけ使えます", true);
            return;
        }
        if (!ConfirmTwice("resetAll"))
        {
            Logger.SendInGame("設定を全部初めの値に戻します。よければもう一度 Ctrl+Delete", true);
            return;
        }
        RecordUndo("設定を全部初めの値に戻す");
        foreach (var option in OptionItem.AllOptions.ToArray())
            if (option.Id > 0) option.SetValue(option.DefaultValue, false);
        Modules.OptionSaver.Save();
        AfterVoteApplied(); // 設定画面が開いていれば描き直す
        Logger.Info("Ctrl+Delete で設定を全部初めの値に戻した", "ZeroSettingUI");
        Logger.SendInGame("設定を全部初めの値に戻しました(設定画面の「元に戻す」で戻せます)", true);
    }

    /// <summary>「元に戻す」ボタンの見た目 (戻せない時は灰色)</summary>
    private static void PaintUndoButton(Templates.SimpleButton button)
    {
        if (Templates.SimpleButton.IsNullOrDestroyed(button)) return;
        bool can = CanUndo;
        button.Label.text = can ? "元に戻す" : "<color=#7a8399>元に戻す</color>";
        button.NormalSprite.color = can ? ButtonColor : OffColor;
    }
}
