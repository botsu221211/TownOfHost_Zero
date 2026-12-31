using System;
using System.Collections.Generic;
using System.Linq;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// 試合中のエラーの扱い (TOH_Zero)
/// ・役職ごとの処理(会議の始め・終わり、追放、通報など)でエラーが起きても、その役職の処理だけ飛ばして試合は続ける
/// ・会議を終わらせる処理など、試合を進められなくなるエラーは廃村にする
/// ・どちらも、ロビーに戻ったら全員に「前の試合でエラーがあった」と知らせる(ログの場所も)
/// </summary>
public static class MatchErrors
{
    private const string Title = "<color=#ff6060>【エラーのお知らせ】</color>";
    /// <summary>ロビーで知らせる内容(同じものは 1 つ)</summary>
    private static readonly List<string> pending = new();
    private static bool aborted;
    private static bool noticeScheduled;
    private static readonly HashSet<string> reportedThisGame = new();

    /// <summary>役職の名前(ログ・お知らせ用。ここで落ちないように)</summary>
    private static string RoleName(RoleBase role)
    {
        try { return Utils.GetRoleName(role.Player.GetCustomRole()); }
        catch { return role?.GetType().Name ?? "?"; }
    }

    /// <summary>役職ごとの処理を、エラーが起きても止まらないように呼ぶ</summary>
    public static void RunRole(RoleBase role, string what, Action action)
    {
        try { action(); }
        catch (Exception ex) { Report($"{RoleName(role)}の{what}", ex); }
    }

    /// <summary>エラーを記録する(試合は続ける)</summary>
    public static void Report(string where, Exception ex)
    {
        // 毎フレーム呼ばれる処理でログが埋まらないように、同じものは試合ごとに 1 回だけ
        if (!reportedThisGame.Add(where)) return;
        Logger.Error($"{where}でエラー: {ex}", nameof(MatchErrors));
        if (!AmongUsClient.Instance.AmHost) return;
        if (!pending.Contains(where) && pending.Count < 5) pending.Add(where);
    }

    /// <summary>試合を進められないエラー: 記録して廃村にする</summary>
    public static void Abort(string where, Exception ex)
    {
        Report($"{where}(試合を続けられないので廃村にしました)", ex);
        if (!AmongUsClient.Instance.AmHost || aborted) return;
        aborted = true;
        if (!AutoAbort.EndAsDraw($"エラー({where})"))
            Logger.Warn("廃村にできませんでした", nameof(MatchErrors));
    }

    [Attributes.GameModuleInitializer]
    public static void Init()
    {
        aborted = false;
        reportedThisGame.Clear();
    }

    /// <summary>ロビーに戻った時(人が入るたびに呼ばれる)。前の試合のエラーを全員に知らせる</summary>
    public static void OnHostReturnedToLobby()
    {
        if (!AmongUsClient.Instance.AmHost || noticeScheduled || pending.Count == 0) return;
        noticeScheduled = true;
        // 試合結果・役職図鑑のお知らせの後に出す
        _ = new LateTask(() =>
        {
            noticeScheduled = false;
            if (!GameStates.IsLobby || pending.Count == 0) return;
            var text = "前の試合で MOD のエラーが起きました。\n"
                + string.Join("\n", pending.Select(p => $"・{p}"))
                + "\n\n廃村と書いていないものは、その処理だけ飛ばして試合を続けました。"
                + "\n<size=80%><color=#aaaaaa>ホストの方: BepInEx/LogOutput.log を開発者に送ってください</color></size>";
            Utils.SendMessageAutoSplit(text, true, Title);
            pending.Clear();
        }, 10f, "MatchErrors.LobbyNotice");
    }
}
