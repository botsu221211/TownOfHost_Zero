using System.Linq;
using System.Text;
using UnityEngine;

namespace TownOfHostZero.Modules;

/// <summary>
/// /gh: 死んだ人のための役職の早見 (TOH_Zero)。全員の役職・生死・死因を、打った本人にだけまとめて出す。
/// 出る中身は、幽霊の画面で名前の上に出ている物と同じ (幽霊の設定で隠している物は、ここでも出さない)
/// </summary>
public static class GhostList
{
    private static readonly string Title = Utils.ColorString(Palette.LightBlue, "【みんなの役職】");

    public static void Show(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        if (!GameStates.IsInGame) { Reply(player, "/gh は試合中、死んだ後に使えます。\n前の試合の結果は /l で見られます。"); return; }
        if (player.IsAlive() && !GMSettings.IsGM(player)) { Reply(player, "/gh は死んだ後に使えます。"); return; }
        if (Roles.AddOns.Common.Infinity.HidesRolesFrom(player)) { Reply(player, "インフィニティは生き返るので、ほかの人の役職は見られません。"); return; }

        var alive = new StringBuilder();
        var dead = new StringBuilder();
        bool anyRole = false;
        foreach (var pc in Main.AllPlayerControls.Where(p => p != null && p.Data != null && !CustomNetObject.Is(p)).OrderBy(p => p.PlayerId))
        {
            var role = RoleText.GetDisplayRoleName(false, player, pc).Replace("\n", "");
            var team = RoleText.GetDisplayTeamMark(player, pc);
            if (pc != player && (role != "" || team != "")) anyRole = true;
            var name = Main.AllPlayerNames.TryGetValue(pc.PlayerId, out var n) ? n : pc.Data.PlayerName;
            var color = Main.PlayerColors.TryGetValue(pc.PlayerId, out var c) ? c : (Color32)Color.white;
            var sb = pc.IsAlive() ? alive : dead;
            sb.Append($"\n{Utils.ColorString(color, "●")}{name}　{team}{role}");
            if (player.KnowDeathReason(pc)) sb.Append(' ').Append(Utils.DeathReasonText(pc.PlayerId, player));
        }
        if (!anyRole) { Reply(player, "この部屋では、死んだ人にもほかの人の役職を見せない設定になっています。"); return; }

        var text = new StringBuilder();
        text.Append("<color=#7dffa8>■ 生きている人</color>").Append(alive.Length > 0 ? alive : "\n(いません)");
        if (dead.Length > 0) text.Append("\n\n<color=#aaaaaa>■ 死んだ人</color>").Append(dead);
        Reply(player, text.ToString());
    }

    private static void Reply(PlayerControl to, string text) => Utils.SendMessageAutoSplit(text, true, Title, to.PlayerId);
}
