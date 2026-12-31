using System.Collections.Generic;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;

namespace TownOfHostZero.Modules;

/// <summary>
/// ほかの人にクルーに見せているファントムの役職 (ノックアウター・執行官など) のボタンの直し (TOH_Zero)。
/// ファントムのボタンを押すたびに、本人にだけ役職を「インポスター → ファントム」と送り直してボタンを元に戻しているが、
/// 連打すると、本人の端末が透明になる準備の途中で「ファントム」を受け取れず、インポスターのまま (ファントムのボタンが消える) になることがある。
/// 最後に押してから少し待って、もう一度「ファントム」を送り直す (押し続けている間は送らない)
/// </summary>
public static class PhantomButtonFix
{
    private const float ResendDelay = 0.8f;
    private static readonly Dictionary<byte, float> lastReset = new();

    public static void ScheduleResend(PlayerControl phantom)
    {
        if (phantom == null) return;
        var id = phantom.PlayerId;
        var stamp = Time.time;
        lastReset[id] = stamp;
        _ = new LateTask(() =>
        {
            if (!lastReset.TryGetValue(id, out var t) || t != stamp) return; // もっと後に押された
            lastReset.Remove(id);
            if (phantom == null || !phantom.IsAlive() || !GameStates.IsInTask || !AmongUsClient.Instance.AmHost) return;
            var clientId = phantom.GetClientId();
            if (clientId < 0) return;
            var writer = AmongUsClient.Instance.StartRpcImmediately(phantom.NetId, (byte)RpcCalls.SetRole, SendOption.Reliable, clientId);
            writer.Write((ushort)RoleTypes.Phantom);
            writer.Write(true);
            AmongUsClient.Instance.FinishRpcImmediately(writer);
            // 役職を送り直すとキルの待ちが戻ることがあるので、役職の決めた長さで数え直す
            phantom.SetKillCooldown();
            Logger.Info($"{phantom.GetNameWithRole()} にファントムを送り直した (ボタンが消えないように)", nameof(PhantomButtonFix));
        }, ResendDelay, "PhantomButtonFix.Resend");
    }
}
