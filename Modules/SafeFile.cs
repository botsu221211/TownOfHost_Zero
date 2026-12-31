using System;
using System.IO;

namespace TownOfHostZero.Modules;

/// <summary>
/// 壊れにくいファイルの書き込み・読み込み (TOH_Zero)。設定の保存 (OptionSaver) で使う
/// ・書く時: いったん「.tmp」に書いてから差し替える。前の中身は「.bak」に残す
///   (書いている途中でゲームが落ちた・閉じられた時に、ファイルが途中で切れて設定が全部消えるのを防ぐ)
/// ・読む時: 本体が空・読めない時は「.bak」から読む。読めなかった本体は「.broken-日時」に写して残す
/// ・ゲームの動きは変えない
/// </summary>
public static class SafeFile
{
    private static readonly LogHandler logger = Logger.Handler(nameof(SafeFile));

    public static void WriteAllText(string path, string text)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        if (File.Exists(path) && new FileInfo(path).Length > 0)
        {
            try { File.Copy(path, path + ".bak", true); }
            catch (Exception ex) { Logger.Swallowed(ex); }
        }
        File.Move(tmp, path, true);
    }

    /// <summary>
    /// path を読んで parse する。本体がだめなら .bak を読む。どちらもだめなら false
    /// (fromBackup = .bak から読んだ)
    /// </summary>
    public static bool TryRead<T>(string path, Func<string, T> parse, out T value, out bool fromBackup) where T : class
    {
        fromBackup = false;
        if (TryParse(path, parse, out value, out var why)) return true;
        if (File.Exists(path) && new FileInfo(path).Length > 0)
        {
            // 読めなかった本体は残しておく (あとで原因を調べられるように)
            var broken = $"{path}.broken-{DateTime.Now:yyyyMMdd-HHmmss}";
            try { File.Copy(path, broken, true); logger.Warn($"{Path.GetFileName(path)} が読めませんでした({why})。{Path.GetFileName(broken)} に残しました"); }
            catch (Exception ex) { Logger.Swallowed(ex); }
        }
        if (TryParse(path + ".bak", parse, out value, out var whyBak))
        {
            fromBackup = true;
            logger.Warn($"{Path.GetFileName(path)} の代わりに控え(.bak)から読みました");
            return true;
        }
        if (File.Exists(path + ".bak")) logger.Warn($"{Path.GetFileName(path)}.bak も読めませんでした({whyBak})");
        return false;
    }

    private static bool TryParse<T>(string path, Func<string, T> parse, out T value, out string why) where T : class
    {
        value = null;
        why = "";
        try
        {
            if (!File.Exists(path)) { why = "ファイルが無い"; return false; }
            var text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text)) { why = "空"; return false; }
            value = parse(text);
            if (value == null) { why = "中身が null"; return false; }
            return true;
        }
        catch (Exception ex)
        {
            why = $"{ex.GetType().Name}: {ex.Message}";
            return false;
        }
    }
}
