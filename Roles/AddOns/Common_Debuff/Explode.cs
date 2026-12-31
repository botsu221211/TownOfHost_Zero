using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Options;
using TownOfHostZero.Attributes;

namespace TownOfHostZero.Roles.AddOns.Common;

/// <summary>
/// エクスプロード (TOH_Zero のネタ属性)
/// 死亡した時に周りのプレイヤーを巻き込んで爆発する。巻き込まれた人もエクスプロードなら連鎖する
/// </summary>
public static class Explode
{
    private static readonly int Id = (int)offsetId.AddonDebuff + 400;
    private static Color RoleColor = Utils.GetRoleColor(CustomRoles.Explode);
    private static List<byte> playerIdList = new();
    private static OptionItem OptionRadius;

    public static void SetupCustomOption()
    {
        SetupRoleOptions(Id, TabGroup.Addons, CustomRoles.Explode);
        OptionRadius = FloatOptionItem.Create(Id + 10, "ExplodeRadius", new(0.1f, 5f, 0.1f), 1f, TabGroup.Addons, false)
            .SetParent(CustomRoleSpawnChances[CustomRoles.Explode])
            .SetValueFormat(OptionFormat.Multiplier);
    }
    [GameModuleInitializer]
    public static void Init()
    {
        playerIdList = new();
    }
    public static void Add(byte playerId)
    {
        if (!playerIdList.Contains(playerId))
            playerIdList.Add(playerId);
    }

    /// <summary>誰かが死んだ時にホストで呼ぶ</summary>
    public static void OnPlayerDead(PlayerControl target, bool isMeeting)
    {
        if (isMeeting || !playerIdList.Contains(target.PlayerId) || !target.Is(CustomRoles.Explode)) return;

        Vector2 position = target.transform.position;
        // 後追いなどは、キルの処理の後で死因が書き換わるので、少し待ってから死因を見る
        _ = new LateTask(() => Fire(target, position), 0.2f, "Explode");
    }

    private static void Fire(PlayerControl target, Vector2 position)
    {
        if (!GameStates.IsInTask || GameStates.IsMeeting || target == null) return;

        var state = PlayerState.GetByPlayerId(target.PlayerId);
        if (state.DeathReason is CustomDeathReason.Vote
            or CustomDeathReason.FollowingSuicide
            or CustomDeathReason.Revenge
            or CustomDeathReason.Disconnected) return;

        var killer = target.GetRealKiller();
        var radius = OptionRadius.GetFloat();
        Logger.Info($"{target.GetNameWithRole()} が爆発 (範囲 {radius})", nameof(Explode));

        foreach (var pc in Main.AllAlivePlayerControls.ToArray())
        {
            // 連鎖で先に死んでいる人は飛ばす
            if (!pc.IsAlive() || pc.PlayerId == target.PlayerId || pc.inVent) continue;
            // キルで死んだ時、そのキラーは巻き込まない
            if (killer != null && pc.PlayerId == killer.PlayerId) continue;
            if (Vector2.Distance(position, pc.transform.position) > radius) continue;

            PlayerState.GetByPlayerId(pc.PlayerId).DeathReason = CustomDeathReason.Bombed;
            pc.SetRealKiller(target);
            pc.RpcMurderPlayer(pc);
        }
        Utils.NotifyRoles();
    }
}
