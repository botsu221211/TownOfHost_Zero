using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;

using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Neutral;

/// <summary>
/// プレミアムスター / Premium Star (TOH_Zero・第三陣営)「私の命は一級品」
/// ・タスクを 1 つ終えるごとに、キルガードが 1 枚増える
/// ・タスクを全部終えると、新しいタスクが配られる(何周でもできる)
/// ・タスクの数は、いつも設定の数(通常・ロング・ショート)になる
/// ・ゲーム終了時に生きていれば追加勝利。ただし、自分をキルしようとした人が勝つ側にいると勝てない
///   (ガードで防いだキル・ほかの守りで止まったキル・シスターの祈りで止まったキルも「キルしようとした」に入る)
/// </summary>
public sealed class PremiumStar : RoleBase, IAdditionalWinner
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(PremiumStar),
            player => new PremiumStar(player),
            CustomRoles.PremiumStar,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Neutral,
            (int)Options.offsetId.NeuY + 3400,
            SetupOptionItem,
            "プレミアムスター",
            "#ff8fd8"
        );
    public PremiumStar(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.ForRecompute // タスクはあるが、クルーのタスク勝利には数えない
    )
    {
        guards = 0;
    }

    private static void SetupOptionItem()
    {
        // タスクの数はいつも設定の数にする(上書きは最初からオン)
        Options.OverrideTasksData.Create(RoleInfo, 10, defaults: (true, 2, 1, 2));
    }

    private int guards;
    /// <summary>自分をキルしようとした人</summary>
    private readonly HashSet<byte> attackers = new();

    /// <summary>
    /// キルされそうになった(止まったキルも含む)。CustomRoleManager.RunGuards の最初から呼ぶ
    /// </summary>
    public static void OnKillAttempt(MurderInfo info)
    {
        if (info == null || info.IsSuicide) return;
        try
        {
            var (killer, target) = info.AttemptTuple;
            if (killer == null || target == null || killer.PlayerId == target.PlayerId) return;
            if (killer.GetCustomRole().IsDirectKillRole()) return; // 塗る・賭けるなどはキルではない
            if (target.GetRoleClass() is not PremiumStar ps) return;
            if (ps.attackers.Add(killer.PlayerId))
                Logger.Info($"{killer.GetNameWithRole()} にキルされそうになった (この人とは一緒に勝てない)", nameof(PremiumStar));
        }
        catch (System.Exception ex) { Modules.MatchErrors.Report("プレミアムスターのキル記録", ex); }
    }

    public override bool OnCheckMurderAsTarget(MurderInfo info)
    {
        var (killer, target) = info.AttemptTuple;
        if (info.IsSuicide || killer == null || target.PlayerId != Player.PlayerId) return true;
        if (killer.GetCustomRole().IsDirectKillRole()) return true;
        if (guards <= 0) return true;

        guards--;
        killer.RpcProtectedMurderPlayer(target);
        info.CanKill = false;
        Logger.Info($"{killer.GetNameWithRole()} のキルをガードした (残り{guards}枚)", nameof(PremiumStar));
        Utils.NotifyRoles(SpecifySeer: Player);
        return false;
    }

    public override bool OnCompleteTask()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return true;
        guards++;
        Logger.Info($"{Player.GetNameWithRole()} : キルガード +1 (計{guards}枚)", nameof(PremiumStar));
        // タスクを全部終えたら配り直す(ゼウスと同じ)
        if (MyTaskState.IsTaskFinished)
        {
            var before = MyTaskState.AllTasksCount;
            Player.Data.RpcSetTasks(System.Array.Empty<byte>());
            MyTaskState.AllTasksCount = before + Player.Data.Tasks.Count;
            Player.SyncSettings();
            Logger.Info($"{Player.GetNameWithRole()} : タスクを配り直した ({MyTaskState.CompletedTasksCount}/{MyTaskState.AllTasksCount})", nameof(PremiumStar));
        }
        return true; // 名前の表示はこの後 CompleteTask の処理がまとめて直す
    }

    // ジャッカル・海賊・九尾の狐などの勝ちは、人ではなく役職(WinnerRoles)で入っている
    private static bool IsWinner(byte id)
        => CustomWinnerHolder.WinnerIds.Contains(id)
            || (Utils.GetPlayerById(id) is { } pc && CustomWinnerHolder.WinnerRoles.Contains(pc.GetCustomRole()));

    public bool CheckWin(ref CustomRoles winnerRole)
    {
        if (!Player.IsAlive()) return false;
        var blocker = attackers.FirstOrDefault(IsWinner, byte.MaxValue);
        if (blocker != byte.MaxValue)
        {
            Logger.Info($"キルしようとした人({Utils.GetPlayerById(blocker)?.GetNameWithRole()})が勝つので、追加勝利しない", nameof(PremiumStar));
            return false;
        }
        return true;
    }

    public override string GetProgressText(bool comms = false)
        => Utils.ColorString(RoleInfo.RoleColor, $"[ガード{guards}]");
}
