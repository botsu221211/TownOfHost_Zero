namespace TownOfHostZero;

/// <summary>
/// 設定画面の数字の箱を押すと、数字を直接打ち込める (TOH_Zero)。打ち方は NumberOptionInput と同じ (Enter で決定・Esc でやめる)
/// </summary>
public static partial class ZeroSettingUI
{
    /// <param name="first">true: 1 つ目の値 (役職なら確率)  false: 役職の人数</param>
    private static void BeginTyping(RowUI r, bool first)
    {
        var e = r.Entry;
        if (e == null) return;
        var opt = e.Option;
        if (!first && !Options.CustomRoleCounts.TryGetValue(e.Role, out opt)) return;
        if (opt == null || opt.IsFixValue || opt is not (IntegerOptionItem or FloatOptionItem)) return;
        SetSearchFocus(false); // 検索の文字入力とぶつからないように
        var text = first ? r.AValue : r.BValue;
        NumberOptionInput.BeginFree(text, value =>
        {
            RecordUndo(opt.Name);
            int before = opt.GetInt();
            NumberOptionInput.ApplyToItem(opt, value);
            if (first) AfterSpawnChanged(e, before);
            Rebuild(false);
        }, () => Rebuild(false));
    }
}
