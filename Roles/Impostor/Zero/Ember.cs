using System.Collections.Generic;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;
using TownOfHostZero.Roles.Neutral;

namespace TownOfHostZero.Roles.Impostor;

/// <summary>
/// エンバー / Ember (インポスター置き換えのインポスター)
///   普通のキルで死体が残らない (焼き尽くす)。死因は「焼死」
///   設定で: 会議の時、焼かれて消えた人に印 (全員に見える)
/// </summary>
public sealed class Ember : RoleBase, IImpostor
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Ember),
            player => new Ember(player),
            CustomRoles.Ember,
            () => RoleTypes.Impostor,
            CustomRoleTypes.Impostor,
            (int)Options.offsetId.ImpY + 3800,
            SetupOptionItem,
            "エンバー"
        );
    public Ember(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        Burned.Clear();
        CustomRoleManager.MarkOthers.Add(GetMarkOthers);
    }
    public override void OnDestroy() => Burned.Clear();

    private static OptionItem OptionKillCooldown, OptionShowMark;
    enum OptionName { EmberShowMark }
    private static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 35f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionShowMark = BooleanOptionItem.Create(RoleInfo, 11, OptionName.EmberShowMark, true, false);
    }
    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();

    /// <summary>焼かれて消えた人</summary>
    private static readonly HashSet<byte> Burned = new();

    /// <summary>キルの代わりに、死体を残さずに倒す (ガード役職の判定はこの前に済んでいる)</summary>
    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (!info.CanKill || !info.DoKill || info.IsSuicide) return;
        var target = info.AttemptTarget;
        if (target == null || target.PlayerId == Player.PlayerId) return;
        info.DoKill = false;

        var state = PlayerState.GetByPlayerId(target.PlayerId);
        target.SetRealKiller(Player);
        state.DeathReason = CustomDeathReason.Burned;
        state.SetDead();
        target.RpcSetRoleNormal(RoleTypes.CrewmateGhost);
        target.Exiled();
        target.RpcExileV3();
        Burned.Add(target.PlayerId);
        Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} を焼き尽くした (死体なし)", nameof(Ember));
        // キルの後と同じ道連れの処理
        Roles.AddOns.Common.Lovers.KillSuicide(target.PlayerId);
        Janitor.KillSuicide(target.PlayerId);
        Roles.Unit.SignalAndCalling.OnPlayerDead(target.PlayerId, false);
        Reindeer.OnPlayerDead(target.PlayerId, false);
        Demiage.OnPlayerDead(target.PlayerId, false);
        Modules.DeathNotice.OnMurdered(target);
        Player.SetKillCooldown();
        Utils.NotifyRoles(ForceLoop: true);
    }

    /// <summary>会議の時、焼かれて消えた人に印 (全員に見える)</summary>
    private static string GetMarkOthers(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (!isForMeeting || !OptionShowMark.GetBool() || !Burned.Contains(seen.PlayerId)) return "";
        return Utils.ColorString(new Color32(255, 110, 30, 255), "▲");
    }
}
