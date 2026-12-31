using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Roles.Crewmate;

public sealed class Sophia : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Sophia),
            player => new Sophia(player),
            CustomRoles.Sophia,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            (int)Options.offsetId.CrewY + 3300,
            SetupOptionItem,
            "ソフィア",
            "#7fd6ff"
        );
    public Sophia(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        step = OptionTaskStep.GetInt();
        nextTarget = step;
        completedTotal = 0;
    }

    private static OptionItem OptionTaskStep;
    enum OptionName
    {
        SophiaTaskStep,
    }

    private readonly int step;
    private int nextTarget;
    private int completedTotal;

    private static void SetupOptionItem()
    {
        OptionTaskStep = IntegerOptionItem.Create(RoleInfo, 10, OptionName.SophiaTaskStep, new(2, 10, 2), 2, false)
            .SetValueFormat(OptionFormat.Pieces);
    }

    public override bool OnCompleteTask()
    {
        completedTotal++;
        return true;
    }

    public override void OnStartMeeting()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return;
        if (completedTotal < nextTarget) return;

        var candidates = PlayerControl.AllPlayerControls.ToArray()
            .Where(p => p != null && p.IsAlive() && p.PlayerId != Player.PlayerId)
            .ToList();
        if (candidates.Count == 0) return;

        nextTarget = (completedTotal / step + 1) * step;

        var target = candidates[Random.Range(0, candidates.Count)];
        var roleName = Utils.GetRoleName(target.GetCustomRole());
        Logger.Info($"{Player.GetNameWithRole()} : 総数 {completedTotal} で通知 => {target.GetNameWithRole()}", nameof(Sophia));

        _ = new LateTask(() =>
        {
            if (!GameStates.IsMeeting || Player == null || !Player.IsAlive()) return;
            var title = Utils.ColorString(RoleInfo.RoleColor, Translator.GetString("Sophia"));
            Utils.SendMessageAutoSplit(string.Format(Translator.GetString("SophiaResult"), roleName), true, title, Player.PlayerId);
        }, 4f, "Sophia.Notify");
    }
}
