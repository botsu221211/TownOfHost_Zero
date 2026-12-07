using System.Linq;
using TownOfHostY.Roles.Core;

namespace TownOfHostY.Modules;

/// <summary>
/// 期間限定: クリスマス機能 (TOH_Zero)
/// ・ラバーズは爆破でしか死なない: ラバーズ(とスカーレットと本命の組)は、普通のキル(キルボタン)では死なない。
///   爆破(花火職人・自爆魔など)・追放・後追いなどでは今まで通り死ぬ
/// ・クリスマス役職がいる時通知: クリスマス役職が配られた試合で、最初の会議の始めに全員へ「メリークリスマス！」と知らせる
///   (誰が・どの役職かは言わない)
/// </summary>
public static class Christmas
{
    private static OptionItem OptLoversBombOnly;
    private static OptionItem OptRoleNotice;

    /// <summary>クリスマス役職(「これクリスマス役職」と言われたらここに足す)</summary>
    public static readonly CustomRoles[] ChristmasRoles =
    {
        CustomRoles.Santa,
        CustomRoles.Reindeer,
        CustomRoles.Rudolph,
        CustomRoles.Blizzard,
        CustomRoles.Krampus,
        CustomRoles.GingerMan,
        CustomRoles.FriedPotato,     // 期間限定でフライドチキン
        CustomRoles.MadFriedPotato,  // 期間限定でマッドフライドチキン
    };
    /// <summary>この試合の最初の会議で通知するか</summary>
    private static bool pendingRoleNotice;

    public static void SetupCustomOption(int id)
    {
        TextOptionItem.Create(id, "Head.Christmas", TabGroup.ModMainSettings)
            .SetColor(new UnityEngine.Color32(60, 200, 90, 255))
            .SetGameMode(CustomGameMode.Standard);
        OptLoversBombOnly = BooleanOptionItem.Create(id + 1, "ChristmasLoversBombOnly", false, TabGroup.ModMainSettings, false)
            .SetGameMode(CustomGameMode.Standard);
        OptRoleNotice = BooleanOptionItem.Create(id + 2, "ChristmasRoleNotice", false, TabGroup.ModMainSettings, false)
            .SetGameMode(CustomGameMode.Standard);
    }

    /// <summary>役職が配られた直後に呼ぶ(ホスト)</summary>
    public static void OnRolesAssigned()
    {
        pendingRoleNotice = false;
        if (!AmongUsClient.Instance.AmHost || !(OptRoleNotice?.GetBool() ?? false)) return;
        pendingRoleNotice = Main.AllPlayerControls.Any(pc => pc != null && ChristmasRoles.Contains(pc.GetCustomRole()));
        if (pendingRoleNotice) Logger.Info("クリスマス役職がいるので、最初の会議で通知する", nameof(Christmas));
    }

    /// <summary>会議の始めに呼ぶ。最初の会議だけ、全員にクリスマスの通知を出す</summary>
    public static void OnMeetingStart()
    {
        if (!AmongUsClient.Instance.AmHost || !pendingRoleNotice) return;
        pendingRoleNotice = false;
        Utils.SendMessageAutoSplit(
            "<size=130%><color=#ff4040>メ</color><color=#3cc85a>リ</color><color=#ff4040>ー</color><color=#3cc85a>ク</color><color=#ff4040>リ</color><color=#3cc85a>ス</color><color=#ff4040>マ</color><color=#3cc85a>ス</color><color=#ffd84d>！</color></size>\n"
            + "この船には<color=#3cc85a>クリスマスの役職</color>が紛れ込んでいます…<color=#ffd84d>★</color>",
            true, "<color=#3cc85a>【クリスマス】</color>");
    }

    public static bool LoversBombOnly => OptLoversBombOnly?.GetBool() ?? false;

    /// <summary>ラバーズ・スカーレットの本命同士か</summary>
    public static bool IsProtectedLover(PlayerControl pc)
        => pc != null && (pc.Is(CustomRoles.Lovers) || Roles.Neutral.Scarlet.IsInHonmeiPair(pc.PlayerId));

    /// <summary>
    /// キルのチェック(CheckMurder)で呼ぶ。守った時は true(キルは無し・キルした人にはガードのモーション)。
    /// 爆破はこのチェックを通らないので、そのまま死ぬ
    /// </summary>
    public static bool LoversGuard(MurderInfo info)
    {
        if (!LoversBombOnly || info.IsSuicide) return false;
        (var killer, var target) = info.AttemptTuple;
        if (!IsProtectedLover(target)) return false;

        killer.RpcProtectedMurderPlayer(target);
        info.CanKill = false;
        killer.SetKillCooldown();
        Logger.Info($"{killer.GetNameWithRole()} -> {target.GetNameWithRole()} : ラバーズなので普通のキルでは死なない(クリスマス)", nameof(Christmas));
        return true;
    }
}
