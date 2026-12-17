using System.Collections.Generic;

namespace TownOfHostY;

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
        Logger.Info($"元に戻した: {snap.Label} ({changed}個の設定)", "ZeroSettingUI");
        if (presetPanel != null) UpdatePresetPanel();
        RefreshOptionPanel();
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
