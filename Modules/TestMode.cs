using System;
using System.Collections.Generic;
using UnityEngine;

using TownOfHostY.Roles.Core;

namespace TownOfHostY.Modules;

/// <summary>
/// テストモード (TOH_Zero)。「ゲームを終了しない」の下の「誰も死なない」。2 人などの少ない人数で役職を試す用
/// キル (どの役職の攻撃でも) を止めて、キルした人のキルクールだけ入れ直す。会議の追放では普通に死ぬ
/// </summary>
public static class TestMode
{
    private static OptionItem OptNoDeath;

    public static void SetupCustomOption(OptionItem parent)
    {
        OptNoDeath = BooleanOptionItem.Create((int)Options.offsetId.System + 101, "NoGameEndNoDeath", false, TabGroup.ModMainSettings, false)
            .SetParent(parent)
            .SetGameMode(CustomGameMode.All);
    }

    /// <summary>
    /// 止めたキルの知らせ (キルフラッシュ・ログ) を前に出した時刻 (倒されそうになった人ごと)。
    /// 白狐の餓死のように毎フレーム死のうとする処理があると、知らせを毎回出すとキルフラッシュの通信 (リアクターの警告) が
    /// 1 秒に 90 回ほど飛び、サーバーに不正と判定されて部屋ごと切断された (2026-12-14)。同じ人には 1 秒に 1 回までにする
    /// </summary>
    private static readonly Dictionary<byte, float> lastNoticeAt = new();
    private const float NoticeGap = 1f;

    [Attributes.GameModuleInitializer]
    public static void Init() => lastNoticeAt.Clear();

    public static bool NoDeath => Options.NoGameEnd.GetBool() && OptNoDeath?.GetBool() == true;

    /// <summary>キルを止めた時は true (RpcMurderPlayer から呼ぶ)</summary>
    public static bool BlockDeath(PlayerControl caller, PlayerControl target)
    {
        if (!NoDeath || !AmongUsClient.Instance.AmHost || !GameStates.IsInGame || caller == null || target == null) return false;
        if (CustomNetObject.Is(target)) return false;
        var state = PlayerState.GetByPlayerId(target.PlayerId);
        var notice = !lastNoticeAt.TryGetValue(target.PlayerId, out var at) || Time.time - at >= NoticeGap;
        if (notice)
        {
            lastNoticeAt[target.PlayerId] = Time.time;
            Logger.Info($"テストモード: {caller.GetNameWithRole()} → {target.GetNameWithRole()} のキルを止めた", nameof(TestMode));
        }
        // 止めたキルの記録を消す (残っていると、後で死んだ時に前の人が倒したことになる)
        CustomRoleManager.CheckMurderInfos.Remove(caller.PlayerId);
        state.RealKiller = (DateTime.MinValue, byte.MaxValue);
        if (caller != target) caller.SetKillCooldown(); // キルボタンのキル: 止めるとキルクールが戻らないので入れ直す
        if (notice) target.KillFlash();
        return true;
    }
}
