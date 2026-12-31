using System.Linq;
using UnityEngine;

namespace TownOfHostZero.Modules;

/// <summary>
/// 人数でプリセットを自動で切り替える (TOH_Zero・MOD の設定のプリセットの下)。
/// プリセットごとに「この人数から使う」を決めておくと、試合を始める時に、今の人数で使える中で一番人数の多いプリセットにする。
/// 0 のプリセットは使わない。どれにも当てはまらなければ今のプリセットのまま。
/// この設定はプリセットごとではなく 1 つだけ (プリセットを切り替えても変わらない)
/// </summary>
public static class AutoPreset
{
    private static OptionItem Enabled;
    private static readonly OptionItem[] MinPlayers = new OptionItem[OptionItem.NumPresets];

    public static void SetupCustomOption(int id)
    {
        Enabled = BooleanOptionItem.Create(id, "AutoPreset", false, TabGroup.ModMainSettings, true)
            .SetColor(new Color32(204, 204, 0, 255))
            .SetGameMode(CustomGameMode.All);
        for (int i = 0; i < MinPlayers.Length; i++)
        {
            MinPlayers[i] = IntegerOptionItem.Create(id + 1 + i, $"AutoPresetMin{i + 1}", new(0, 15, 1), 0, TabGroup.ModMainSettings, true)
                .SetParent(Enabled)
                .SetValueFormat(OptionFormat.Players)
                .SetGameMode(CustomGameMode.All);
        }
    }

    /// <summary>試合を始める時に呼ぶ (ホスト)</summary>
    public static void Apply()
    {
        if (!AmongUsClient.Instance.AmHost || Enabled == null || !Enabled.GetBool()) return;
        if (!OptionItem.FastOptions.TryGetValue(OptionItem.PresetId, out var preset)) return;
        var count = Main.AllPlayerControls.Count(p => p != null && !CustomNetObject.Is(p));
        int best = -1, bestMin = 0;
        for (int i = 0; i < MinPlayers.Length; i++)
        {
            var min = MinPlayers[i].GetInt();
            if (min <= 0 || min > count || min <= bestMin) continue;
            best = i;
            bestMin = min;
        }
        if (best < 0)
        {
            Logger.Info($"{count}人: 当てはまるプリセットが無いので、今のプリセット ({preset.GetValue() + 1}) のまま", nameof(AutoPreset));
            return;
        }
        if (preset.GetValue() == best) return;
        Logger.Info($"{count}人なので、プリセット {preset.GetValue() + 1} → {best + 1} に切り替えた", nameof(AutoPreset));
        preset.SetValue(best);
        Utils.SendMessageAutoSplit($"{count}人なので、プリセット {best + 1} に自動で切り替えました。", true);
    }
}
