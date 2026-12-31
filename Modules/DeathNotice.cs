using static TownOfHostZero.Translator;

namespace TownOfHostZero.Modules;

/// <summary>
/// 何で死んだ？通知 (TOH_Zero・MOD の設定「幽霊設定」でオンオフ)。
/// キルされた人にだけ、死んだ理由と倒した人をチャットで知らせる。派手な役職にやられても、何が起きたか分かるように。
/// 倒した人の役職は、「幽霊は他人の役職が見えない」がオフの時だけ出す
/// </summary>
public static class DeathNotice
{
    public static OptionItem Option;
    private const string Title = "<color=#ff6b6b>【あなたは倒されました】</color>";

    /// <summary>キルの後の処理から呼ぶ (ホスト)。死因はキルの後の処理で決まることがあるので、少し待ってから送る</summary>
    public static void OnMurdered(PlayerControl target)
    {
        if (!AmongUsClient.Instance.AmHost || target == null || Option == null || !Option.GetBool()) return;
        if (target.PlayerId == PlayerControl.LocalPlayer.PlayerId || CustomNetObject.Is(target)) return;
        if (target.GetClientId() == -1) return;
        var id = target.PlayerId;
        _ = new LateTask(() =>
        {
            try { Send(id); }
            catch (System.Exception ex) { Logger.Swallowed(ex); }
        }, 0.5f, "DeathNotice");
    }

    private static void Send(byte id)
    {
        if (!GameStates.IsInGame) return;
        var state = PlayerState.GetByPlayerId(id);
        if (state == null || !state.IsDead) return;
        var reason = GetString("DeathReason." + state.DeathReason);
        var killerId = state.GetRealKiller();
        string by;
        if (killerId == byte.MaxValue) by = "分からない";
        else if (killerId == id) by = "自分 (自滅)";
        else
        {
            var killer = Utils.GetPlayerById(killerId);
            var name = Main.AllPlayerNames.TryGetValue(killerId, out var n) ? n : killer?.Data?.PlayerName ?? "???";
            by = Utils.ColorString(Main.PlayerColors.TryGetValue(killerId, out var c) ? c : UnityEngine.Color.white, name);
            if (killer != null && !Options.GhostCantSeeOtherRoles.GetBool() && !Roles.AddOns.Common.Infinity.HidesRolesFrom(Utils.GetPlayerById(id)))
                by += $"　({Utils.ColorString(Utils.GetRoleColor(killer.GetCustomRole()), Utils.GetRoleName(killer.GetCustomRole()))})";
        }
        Utils.SendMessageAutoSplit($"理由: <color=#ffd84d>{reason}</color>\n倒した人: {by}", true, Title, id);
        Logger.Info($"{id} に死んだ理由を知らせた ({state.DeathReason})", nameof(DeathNotice));
    }
}
