using System.Linq;
using UnityEngine;
using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// 期間限定: クリスマス機能 (TOH_Zero)
/// ・ラバーズは爆破でしか死なない: ラバーズ(とスカーレットと本命の組)は、普通のキル(キルボタン)では死なない。
///   爆破(花火職人・自爆魔など)・追放・後追いなどでは今まで通り死ぬ
/// ・クリスマス役職がいる時通知: クリスマス役職が配られた試合で、最初の会議の始めに全員へ「メリークリスマス！」と知らせる
///   (誰が・どの役職かは言わない)
/// ・ラバーズに触れたら爆破 (v1.0.6 だけ): ラバーズとほかの人が触れると爆発する。バージョンを上げると設定ごと自動で消える
/// </summary>
public static class Christmas
{
    /// <summary>クリスマス機能の欄を出すか。12月に true、1月に false にする(false の間は設定が無く、全部オフ)</summary>
    private static readonly bool Enabled = false;

    private static OptionItem OptLoversBombOnly;
    private static OptionItem OptRoleNotice;
    private static OptionItem OptTouchBomb;
    private static OptionItem OptTouchBombWho;
    private static OptionItem OptTouchBombGrace;

    /// <summary>「ラバーズに触れたら爆破」が使えるバージョン</summary>
    private const string TouchBombVersion = "1.0.6";
    private static readonly string[] TouchBombWhoTexts = { "ChristmasTouchBombToucher", "ChristmasTouchBombLover", "ChristmasTouchBombBoth" };
    private const float TouchRadius = 0.6f;
    /// <summary>触れても爆発しない残りの秒数 (試合の始めと会議の後は、みんなが集まっているので)</summary>
    private static float touchGrace;

    /// <summary>クリスマス役職(「これクリスマス役職」と言われたらここに足す)</summary>
    public static readonly CustomRoles[] ChristmasRoles =
    {
        CustomRoles.Santa,
        CustomRoles.Reindeer,
        CustomRoles.Rudolph,
        CustomRoles.Blizzard,
        CustomRoles.Krampus,
        CustomRoles.GingerMan,
        CustomRoles.FriedPotato,     // 12月はフライドチキン
        CustomRoles.MadFriedPotato,  // 12月はマッドフライドチキン
    };
    /// <summary>この試合の最初の会議で通知するか</summary>
    private static bool pendingRoleNotice;

    public static void SetupCustomOption(int id)
    {
        if (!Enabled) return;
        TextOptionItem.Create(id, "Head.Christmas", TabGroup.ModMainSettings)
            .SetColor(new UnityEngine.Color32(60, 200, 90, 255))
            .SetGameMode(CustomGameMode.Standard);
        OptLoversBombOnly = BooleanOptionItem.Create(id + 1, "ChristmasLoversBombOnly", false, TabGroup.ModMainSettings, false)
            .SetGameMode(CustomGameMode.Standard);
        OptRoleNotice = BooleanOptionItem.Create(id + 2, "ChristmasRoleNotice", false, TabGroup.ModMainSettings, false)
            .SetGameMode(CustomGameMode.Standard);
        if (Main.PluginVersion != TouchBombVersion) return;
        OptTouchBomb = BooleanOptionItem.Create(id + 3, "ChristmasLoversTouchBomb", false, TabGroup.ModMainSettings, false)
            .SetGameMode(CustomGameMode.Standard);
        OptTouchBombWho = StringOptionItem.Create(id + 4, "ChristmasTouchBombWho", TouchBombWhoTexts, 0, TabGroup.ModMainSettings, false)
            .SetParent(OptTouchBomb).SetGameMode(CustomGameMode.Standard);
        OptTouchBombGrace = IntegerOptionItem.Create(id + 5, "ChristmasTouchBombGrace", new(3, 30, 1), 10, TabGroup.ModMainSettings, false)
            .SetParent(OptTouchBomb).SetGameMode(CustomGameMode.Standard).SetValueFormat(OptionFormat.Seconds);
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

    public static bool LoversTouchBomb => Options.CurrentGameMode == CustomGameMode.Standard && (OptTouchBomb?.GetBool() ?? false);

    /// <summary>毎フレーム 1 回呼ぶ(ホスト)。ラバーズとほかの人が触れていたら爆発させる</summary>
    public static void CheckTouchBomb()
    {
        if (!AmongUsClient.Instance.AmHost || !LoversTouchBomb || BrawlMode.InGame) return;
        try
        {
            if (!GameStates.IsInTask || ExileController.Instance != null || IntroCutscene.Instance != null)
            {
                touchGrace = OptTouchBombGrace.GetInt();
                return;
            }
            if (touchGrace > 0f) { touchGrace -= Time.fixedDeltaTime; return; }
            if (CustomWinnerHolder.WinnerTeam != CustomWinner.Default) return;

            var players = Main.AllAlivePlayerControls.Where(CanTouch).ToArray();
            var lovers = players.Where(IsProtectedLover).ToArray();
            if (lovers.Length == 0) return;
            foreach (var other in players.Except(lovers))
            {
                var pos = other.GetTruePosition();
                var lover = lovers.FirstOrDefault(l => l.IsAlive() && Vector2.Distance(pos, l.GetTruePosition()) <= TouchRadius
                    && !PhysicsHelpers.AnythingBetween(pos, l.GetTruePosition(), Constants.ShipAndObjectsMask, false)); // 壁越しは触れたことにしない
                if (lover == null || !other.IsAlive()) continue;
                Logger.Info($"{other.GetNameWithRole()} が {lover.GetNameWithRole()} に触れて爆発", nameof(Christmas));
                var who = OptTouchBombWho.GetValue();
                if (who != 1) Bomb(other, lover);
                if (who != 0) Bomb(lover, other);
                Utils.NotifyRoles();
            }
        }
        catch (System.Exception ex) { MatchErrors.Report("ラバーズに触れたら爆破", ex); }
    }

    private static bool CanTouch(PlayerControl pc)
        => pc != null && !CustomNetObject.Is(pc) && !pc.Is(CustomRoles.GM)
            && !pc.inVent && !pc.onLadder && !pc.inMovingPlat
            && Vector2.Distance(pc.GetTruePosition(), new Vector2(-25f, 40f)) > 3f; // エアシップで湧く場所を選んでいる間

    private static void Bomb(PlayerControl target, PlayerControl cause)
    {
        if (!target.IsAlive()) return;
        PlayerState.GetByPlayerId(target.PlayerId).DeathReason = CustomDeathReason.Bombed;
        target.SetRealKiller(cause);
        target.RpcMurderPlayer(target);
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
