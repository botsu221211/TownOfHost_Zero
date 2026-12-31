using System.Collections.Generic;
using System.Linq;

using TownOfHostZero.Roles.AddOns.Common;
using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Options;

namespace TownOfHostZero.Modules;

/// <summary>
/// ドロドロラバーズ (TOH_Zero・属性)「あなたなんていらない」
/// ・ラバーズができた時(試合開始の配役・純愛者)、設定の確率でラバーズがこれに置き換わる(2人とも)
///   中身はラバーズのまま(後追い・恋人の印など)。表示だけ「ドロドロラバーズ」になる
/// ・設定したターンの時にしか勝てない(以内・以上・偶数・奇数・指定)。勝てる時は勝利優先度で勝つ
/// ・勝てるターンが過ぎると(以内・指定の時)、その会議の後に 2 人とも死ぬ
/// ・ターンは純愛者と同じ数え方: 試合の始めが 1、会議が始まるたびに 1 増える
/// </summary>
public static class DoroLovers
{
    private static readonly int Id = (int)offsetId.AddonNeu + 200;

    private static OptionItem OptionOverrideRate;
    private static OptionItem OptionWinPriority;
    private static OptionItem OptionTurnMode;
    private static OptionItem OptionWithin;
    private static OptionItem OptionAtLeast;
    private static OptionItem OptionMin;
    private static OptionItem OptionMax;

    private enum TurnMode { Within, AtLeast, Even, Odd, Range }
    private static readonly string[] TurnModeTexts =
    {
        "DoroLoversModeWithin", "DoroLoversModeAtLeast", "DoroLoversModeEven", "DoroLoversModeOdd", "DoroLoversModeRange",
    };

    public static void SetupCustomOption()
    {
        SetupRoleOptions(Id, TabGroup.Addons, CustomRoles.DoroLovers, (1, 1, 1));
        var parent = CustomRoleSpawnChances[CustomRoles.DoroLovers];
        OptionOverrideRate = IntegerOptionItem.Create(Id + 10, "DoroLoversOverrideRate", new(1, 100, 1), 50, TabGroup.Addons, false)
            .SetParent(parent).SetValueFormat(OptionFormat.Percent);
        OptionWinPriority = IntegerOptionItem.Create(Id + 11, "DoroLoversWinPriority", new(0, 50, 1), 15, TabGroup.Addons, false)
            .SetParent(parent);
        OptionTurnMode = StringOptionItem.Create(Id + 12, "DoroLoversTurnMode", TurnModeTexts, 0, TabGroup.Addons, false)
            .SetParent(parent);
        // 選んだ勝ち方の数字だけ出す
        OptionWithin = IntegerOptionItem.Create(Id + 13, "DoroLoversWithin", new(3, 10, 1), 5, TabGroup.Addons, false)
            .SetParent(parent).SetValueFormat(OptionFormat.Turns).SetEnabled(() => Mode == TurnMode.Within);
        OptionAtLeast = IntegerOptionItem.Create(Id + 14, "DoroLoversAtLeast", new(3, 10, 1), 5, TabGroup.Addons, false)
            .SetParent(parent).SetValueFormat(OptionFormat.Turns).SetEnabled(() => Mode == TurnMode.AtLeast);
        OptionMin = IntegerOptionItem.Create(Id + 15, "DoroLoversMin", new(1, 10, 1), 2, TabGroup.Addons, false)
            .SetParent(parent).SetValueFormat(OptionFormat.Turns).SetEnabled(() => Mode == TurnMode.Range);
        OptionMax = IntegerOptionItem.Create(Id + 16, "DoroLoversMax", new(1, 10, 1), 4, TabGroup.Addons, false)
            .SetParent(parent).SetValueFormat(OptionFormat.Turns).SetEnabled(() => Mode == TurnMode.Range);
    }

    private static TurnMode Mode => (TurnMode)(OptionTurnMode?.GetValue() ?? 0);

    /// <summary>今のターン(試合の始めが 1、会議が始まるたびに +1)</summary>
    public static int Turn { get; private set; } = 1;
    /// <summary>もう抽選したラバーズの組</summary>
    private static readonly HashSet<(byte, byte)> rolled = new();
    private static bool deathScheduled;

    [Attributes.GameModuleInitializer]
    public static void Init()
    {
        Turn = 1;
        rolled.Clear();
        deathScheduled = false;
    }

    /// <summary>勝てるターンか</summary>
    public static bool CanWinAt(int turn)
    {
        switch (Mode)
        {
            case TurnMode.Within: return turn <= OptionWithin.GetInt();
            case TurnMode.AtLeast: return turn >= OptionAtLeast.GetInt();
            case TurnMode.Even: return turn % 2 == 0;
            case TurnMode.Odd: return turn % 2 == 1;
            default:
                var (min, max) = RangeMinMax;
                return min <= turn && turn <= max;
        }
    }
    private static (int min, int max) RangeMinMax
    {
        get
        {
            int a = OptionMin.GetInt(), b = OptionMax.GetInt();
            return a <= b ? (a, b) : (b, a);
        }
    }
    /// <summary>このターンを過ぎたら死ぬ(以内・指定の時だけ。それ以外は -1)</summary>
    private static int Deadline => Mode switch
    {
        TurnMode.Within => OptionWithin.GetInt(),
        TurnMode.Range => RangeMinMax.max,
        _ => -1,
    };

    /// <summary>勝てるターンの説明(本人へのお知らせ用)</summary>
    private static string RuleText => Mode switch
    {
        TurnMode.Within => $"{OptionWithin.GetInt()}ターン以内",
        TurnMode.AtLeast => $"{OptionAtLeast.GetInt()}ターン以上",
        TurnMode.Even => "偶数ターン",
        TurnMode.Odd => "奇数ターン",
        _ => $"{RangeMinMax.min}〜{RangeMinMax.max}ターン",
    };

    private static IEnumerable<PlayerControl> Pair => Lovers.playersList.Where(p => p != null && p.Is(CustomRoles.DoroLovers));
    /// <summary>今のラバーズがドロドロラバーズか</summary>
    public static bool IsDoroPair => Pair.Any();
    /// <summary>この人が今勝てるか(ドロドロラバーズでなければ常に true)</summary>
    public static bool CanWinNow(PlayerControl pc) => pc == null || !pc.Is(CustomRoles.DoroLovers) || CanWinAt(Turn);

    /// <summary>ラバーズの属性が付いた時(CustomRoleManager.SubRoleAdd)。2人そろったら 1 回だけ抽選する</summary>
    public static void OnLoverAdded()
    {
        if (!AmongUsClient.Instance.AmHost || !CustomRoles.DoroLovers.IsEnable()) return;
        var list = Lovers.playersList.Where(p => p != null).ToList();
        if (list.Count != 2 || list.Any(p => p.Is(CustomRoles.DoroLovers))) return;
        var key = list[0].PlayerId < list[1].PlayerId ? (list[0].PlayerId, list[1].PlayerId) : (list[1].PlayerId, list[0].PlayerId);
        if (!rolled.Add(key)) return;
        var rate = OptionOverrideRate.GetInt();
        var hit = IRandom.Instance.Next(100) < rate;
        Logger.Info($"ラバーズ {list[0].GetNameWithRole()} と {list[1].GetNameWithRole()} → ドロドロラバーズの抽選 {rate}%: {(hit ? "当たり" : "はずれ")}", nameof(DoroLovers));
        if (!hit) return;
        foreach (var pc in list) pc.RpcSetCustomRole(CustomRoles.DoroLovers);
        // 試合の途中(純愛者)なら、すぐ本人に知らせる。試合の始めは役職の説明で分かる
        if (GameStates.IsInTask || GameStates.IsMeeting)
            foreach (var pc in list) Notify(pc);
    }

    private static void Notify(PlayerControl pc)
    {
        var deadline = Deadline;
        var text = $"恋人とドロドロラバーズになった。\n勝てるのは {RuleText} の時だけ(今は {Turn} ターン目)。"
            + (deadline > 0 ? $"\n{deadline} ターンを過ぎると、2人とも死んでしまう。" : "");
        Utils.SendMessageAutoSplit(text, true, Utils.ColorString(Utils.GetRoleColor(CustomRoles.DoroLovers), "【ドロドロラバーズ】"), pc.PlayerId);
    }

    /// <summary>会議が始まった時(MeetingHudPatch)。ターンを進め、勝てるターンが過ぎていたら会議の後に死ぬ</summary>
    public static void OnStartMeeting()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        Turn++;
        var deadline = Deadline;
        if (deadline <= 0 || Turn <= deadline || deathScheduled) return;
        var alive = Pair.Where(p => p.IsAlive()).Select(p => p.PlayerId).ToArray();
        if (alive.Length == 0) return;
        deathScheduled = true;
        Logger.Info($"ドロドロラバーズの勝てるターン({deadline})を過ぎたので、会議の後に死亡 (今 {Turn} ターン)", nameof(DoroLovers));
        MeetingHudPatch.TryAddAfterMeetingDeathPlayers(CustomDeathReason.Suicide, alive);
    }

    /// <summary>
    /// 試合が終わる時(CheckGameEndPatch)。ドロドロラバーズが 2 人とも生きていて勝てるターンなら、勝利優先度で勝つ。
    /// ラバーズだけが残って終わったのに勝てるターンでなければ、誰も勝たない
    /// </summary>
    public static bool CheckWinOnGameEnd(CustomWinner originalWinner, GameOverReason reason)
    {
        if (!IsDoroPair) return false;
        var pair = Lovers.playersList.Where(p => p != null).ToList();
        var allAlive = pair.Count == 2 && pair.All(p => p.IsAlive());
        var canWin = allAlive && CanWinAt(Turn) && !reason.Equals(GameOverReason.CrewmatesByTask);
        if (originalWinner == CustomWinner.Lovers && !canWin)
        {
            Logger.Info($"ラバーズだけが残ったが、ドロドロラバーズの勝てるターンではない (今 {Turn} ターン) ので誰も勝たない", nameof(DoroLovers));
            CustomWinnerHolder.ResetAndSetWinner(CustomWinner.None);
            return true;
        }
        // 追加勝利の設定の時は、追加勝利の所で判定する(CanWinNow)
        if (!canWin || Lovers.LoversAddWin.GetBool() || Roles.Neutral.PlatonicLover.AddWin) return false;
        if (!CustomWinnerHolder.SetPriorityWinner(CustomWinner.Lovers, OptionWinPriority.GetInt(), pair.Select(p => p.PlayerId))) return false;
        Logger.Info($"ドロドロラバーズが {Turn} ターン目に勝利 (優先度 {OptionWinPriority.GetInt()})", nameof(DoroLovers));
        return true;
    }
}
