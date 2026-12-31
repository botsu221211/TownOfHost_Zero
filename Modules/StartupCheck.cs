using System;
using System.Collections.Generic;
using System.Linq;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// MOD の起動時チェック (TOH_Zero)
/// ・設定の ID が重複していないか(重複すると、片方の設定が保存・共有されない)
/// ・設定・役職の名前と説明の翻訳(string.Japanese.tsv)が抜けていないか
/// 見つかったものはログに「StartupCheck」として Warn で出すだけで、ゲームの動きは変えない。
/// tools/logcheck.py で遊んだ後にまとめて見られる
/// </summary>
public static class StartupCheck
{
    private const string Tag = "StartupCheck";

    public static void Run()
    {
        try
        {
            int problems = 0;
            if (OptionItem.DuplicatedCount > 0)
            {
                Logger.Warn($"設定の ID が {OptionItem.DuplicatedCount} 個重複しています(上の「ID:… が重複しています」のログを見てください)", Tag);
                problems++;
            }

            // 翻訳の抜け
            var missing = new SortedSet<string>();
            foreach (var option in OptionItem.AllOptions)
            {
                if (option?.Name == null || option is TextOptionItem && option.Name.StartsWith("Head.") is false) continue;
                if (!HasText(option.Name)) missing.Add(option.Name);
            }
            foreach (var role in CustomRoleManager.AllRolesInfo.Keys)
            {
                var name = role.ToString();
                foreach (var key in new[] { name, name + "Info", name + "InfoLong" })
                    if (!HasText(key)) missing.Add(key);
            }
            foreach (var key in missing.Take(50))
                Logger.Warn($"翻訳がありません: {key}", Tag);
            if (missing.Count > 50) Logger.Warn($"…ほか {missing.Count - 50} 個の翻訳がありません", Tag);
            if (missing.Count > 0) problems++;

            Logger.Info(problems == 0 ? "起動時チェック: 問題なし" : $"起動時チェック: 問題あり(上の Warn を見てください)", Tag);
        }
        catch (Exception ex)
        {
            // チェック自体が失敗しても、MOD の起動は止めない
            Logger.Warn($"起動時チェックに失敗: {ex.Message}", Tag);
        }
    }

    /// <summary>翻訳があるか(MOD の翻訳か、本編の文字列)</summary>
    private static bool HasText(string key)
        => Translator.HasString(key) || Enum.TryParse<StringNames>(key, out _);
}
