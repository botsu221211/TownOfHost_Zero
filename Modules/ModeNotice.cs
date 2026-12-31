using System.Collections.Generic;
using UnityEngine;

namespace TownOfHostZero.Modules;

/// <summary>
/// ゲームモードを変えた時に、ロビーの全員にチャットで知らせる (TOH_Zero)
/// ・ゲームモード(スタンダード・かくれんぼ・猫取合戦)と、人狼モード・大乱闘モード・指定闇鍋のオンオフを見る
/// ・続けて押した時に何回も出ないよう、変わってから 2 秒そのままだったら 1 回だけ出す
/// </summary>
public static class ModeNotice
{
    private static readonly string Title = "<color=#ffd84d>【モード変更】</color>";
    private const float Settle = 2f;
    private static string announced;
    private static string pending;
    private static float changedAt;

    private static string CurrentLabel()
    {
        var mode = Options.CurrentGameMode switch
        {
            CustomGameMode.HideAndSeek => "かくれんぼ",
            CustomGameMode.CatchCat => "猫取合戦",
            _ => "スタンダード",
        };
        var extras = new List<string>();
        if (WerewolfMode.Active) extras.Add("人狼モード");
        if (BrawlMode.Active) extras.Add($"大乱闘モード ({(BrawlMode.IsStock ? "ストック制" : "タイム制")})");
        if (DesignatedMix.Active) extras.Add("指定闇鍋");
        if (Christmas.LoversTouchBomb) extras.Add("ラバーズに触れたら爆破");
        return extras.Count == 0 ? mode : string.Join("・", extras);
    }

    /// <summary>ロビーで毎フレーム呼ぶ(ホスト)</summary>
    public static void Tick()
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsLobby) return;
        try
        {
            var label = CurrentLabel();
            if (announced == null) { announced = label; return; } // 起動して最初はお知らせしない
            if (label == announced) { pending = null; return; }
            if (label != pending) { pending = label; changedAt = Time.time; return; }
            if (Time.time - changedAt < Settle) return;
            announced = label;
            pending = null;
            Utils.SendMessageAutoSplit($"ゲームモードが「<color=#ffd84d>{label}</color>」になりました", true, Title);
            Logger.Info($"モード変更を全員に知らせた: {label}", nameof(ModeNotice));
        }
        catch (System.Exception ex) { Logger.Swallowed(ex); }
    }
}
