using System.Collections.Generic;
using System.IO;

namespace TownOfHostZero.Modules;

/// <summary>
/// 初めて部屋に入ってきた人に、自動で /g (はじめての人向けの案内) を出す (TOH_Zero・MOD の設定でオンオフ)。
/// 一度来た人は TOHZ_DATA/SeenPlayers.txt に覚える (キーは役職図鑑と同じフレンドコード・PUID)
/// </summary>
public static class FirstVisitGuide
{
    public static OptionItem Option;
    private const string FilePath = "./TOHZ_DATA/SeenPlayers.txt";
    private static HashSet<string> seen;

    /// <summary>ウェルカムメッセージの後に呼ぶ (ホスト)</summary>
    public static void OnJoined(PlayerControl pc)
    {
        if (!AmongUsClient.Instance.AmHost || pc == null) return;
        var key = RoleCollection.KeyOf(pc);
        if (key == null) return;
        Load();
        if (!seen.Add(key)) return; // 前に来たことがある
        Save();
        if (Option == null || !Option.GetBool()) return;
        Logger.Info($"{pc.Data?.PlayerName} は初めて来たので /g を出した", nameof(FirstVisitGuide));
        BeginnerGuide.Show(pc);
    }

    private static void Load()
    {
        if (seen != null) return;
        seen = new();
        try
        {
            if (File.Exists(FilePath)) foreach (var line in File.ReadAllLines(FilePath)) if (line.Length > 0) seen.Add(line.Trim());
            Logger.Info($"来たことのある人を読み込み ({seen.Count} 人)", nameof(FirstVisitGuide));
        }
        catch (System.Exception ex) { Logger.Warn($"来たことのある人の読み込みに失敗: {ex.Message}", nameof(FirstVisitGuide)); }
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory("./TOHZ_DATA");
            File.WriteAllLines(FilePath, seen);
            Logger.Info($"来たことのある人を保存 ({seen.Count} 人)", nameof(FirstVisitGuide));
        }
        catch (System.Exception ex) { Logger.Warn($"来たことのある人の保存に失敗: {ex.Message}", nameof(FirstVisitGuide)); }
    }
}
