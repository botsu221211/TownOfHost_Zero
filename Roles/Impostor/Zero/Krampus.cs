using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;

using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;
using static TownOfHostZero.Translator;

namespace TownOfHostZero.Roles.Impostor;

/// <summary>
/// クランプス / Krampus (TOH_Zero・クリスマス役職。12月は普通の役職、1月からはネタ役)
/// 「タスクをしない悪い子にお仕置きしよう！」
/// ・キルした人のタスク完了数が設定数以下なら「成功」。次のキルクールが短くなる(成功キルクール。会議を挟むと通常に戻る)
///   設定の日数(1 日目 = 最初の会議の前)になるまでは成功にならない。ニュートラルを成功に含めるかは設定
/// ・自分の近く(範囲は設定)でほかの人がタスクを完了すると、設定の確率で自分にキルフラッシュが起きる
/// ・「キルで属性を付与する」がオンなら、キルするたびに、オンにした属性から 1 つがランダムで自分に付く(持っている属性は除く)
/// ・検知範囲 x1.0 は、エアシップの金庫室の横幅くらい
/// </summary>
public sealed class Krampus : RoleBase, IImpostor
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Krampus),
            player => new Krampus(player),
            CustomRoles.Krampus,
            () => RoleTypes.Impostor,
            CustomRoleTypes.Impostor,
            (int)Options.offsetId.ImpY + 3000,
            SetupOptionItem,
            "クランプス"
        );
    public Krampus(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        day = 1;
        Instances.Add(this);
    }
    public override void OnDestroy() => Instances.Remove(this);

    private static OptionItem OptionNormalKillCooldown;
    private static OptionItem OptionSuccessKillCooldown;
    private static OptionItem OptionSuccessTaskCount;
    private static OptionItem OptionGiveAddon;
    private static OptionItem OptionDetectChance;
    private static OptionItem OptionDetectRange;
    private static OptionItem OptionSuccessDay;
    private static OptionItem OptionIncludeNeutral;
    /// <summary>[属性, 付与するか]</summary>
    private static readonly Dictionary<CustomRoles, OptionItem> AddonOptions = new();
    enum OptionName
    {
        KrampusNormalKillCooldown,
        KrampusSuccessKillCooldown,
        KrampusSuccessTaskCount,
        KrampusGiveAddon,
        KrampusDetectChance,
        KrampusDetectRange,
        KrampusSuccessDay,
        KrampusIncludeNeutral,
    }

    /// <summary>
    /// キルで付く属性。インポスター 1 人に付けても壊れないもの
    /// (ラバーズ・宿敵・チェインシフター(相手が要る)、ラストインポスター(自動で付く)、ワークホース(タスク)、ロイヤルティ(マッド用)は除く)
    /// </summary>
    private static readonly CustomRoles[] GivableAddons =
    {
        CustomRoles.AddWatch, CustomRoles.AddLight, CustomRoles.AddSeer, CustomRoles.Autopsy, CustomRoles.Revenger,
        CustomRoles.Management, CustomRoles.Sending, CustomRoles.TieBreaker, CustomRoles.PlusVote, CustomRoles.Guarding,
        CustomRoles.AddBait, CustomRoles.Refusing, CustomRoles.Revealer, CustomRoles.Sunglasses, CustomRoles.Clumsy,
        CustomRoles.InfoPoor, CustomRoles.NonReport,
    };

    /// <summary>検知範囲 x1.0 の距離(エアシップの金庫室の横幅くらい)</summary>
    private const float BaseDetectDistance = 6f;

    private static void SetupOptionItem()
    {
        OptionNormalKillCooldown = FloatOptionItem.Create(RoleInfo, 10, OptionName.KrampusNormalKillCooldown, new(0f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSuccessKillCooldown = FloatOptionItem.Create(RoleInfo, 11, OptionName.KrampusSuccessKillCooldown, new(0f, 180f, 0.5f), 7.5f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSuccessTaskCount = IntegerOptionItem.Create(RoleInfo, 12, OptionName.KrampusSuccessTaskCount, new(0, 99, 1), 7, false)
            .SetValueFormat(OptionFormat.Pieces);
        OptionGiveAddon = BooleanOptionItem.Create(RoleInfo, 13, OptionName.KrampusGiveAddon, true, false);
        AddonOptions.Clear();
        for (int i = 0; i < GivableAddons.Length; i++)
        {
            var addon = GivableAddons[i];
            var opt = BooleanOptionItem.Create(RoleInfo, 30 + i, "KrampusGiveEachAddon", true, false, OptionGiveAddon);
            opt.ReplacementDictionary = new() { { "%addon%", GetString(addon.ToString()) } };
            AddonOptions[addon] = opt;
        }
        OptionDetectChance = IntegerOptionItem.Create(RoleInfo, 14, OptionName.KrampusDetectChance, new(0, 100, 5), 50, false)
            .SetValueFormat(OptionFormat.Percent);
        OptionDetectRange = FloatOptionItem.Create(RoleInfo, 15, OptionName.KrampusDetectRange, new(0.1f, 3f, 0.05f), 1f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionSuccessDay = IntegerOptionItem.Create(RoleInfo, 16, OptionName.KrampusSuccessDay, new(1, 99, 1), 3, false);
        OptionIncludeNeutral = BooleanOptionItem.Create(RoleInfo, 17, OptionName.KrampusIncludeNeutral, true, false);
    }

    private static readonly List<Krampus> Instances = new();
    /// <summary>今が何日目か(1 日目 = 最初の会議の前)</summary>
    private int day;

    public float CalculateKillCooldown() => OptionNormalKillCooldown.GetFloat();

    public override void AfterMeetingTasks()
    {
        day++;
        // 会議を挟んだら、成功で短くなったキルクールを通常に戻す
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return;
        Player.ResetKillCooldown();
        Player.SyncSettings();
    }

    /// <summary>この人をキルしたら成功か</summary>
    private bool IsSuccessTarget(PlayerControl target)
    {
        if (day < OptionSuccessDay.GetInt()) return false;
        if (target.Is(CustomRoleTypes.Neutral) && !OptionIncludeNeutral.GetBool()) return false;
        var completed = target.GetPlayerTaskState()?.CompletedTasksCount ?? 0;
        return completed <= OptionSuccessTaskCount.GetInt();
    }

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (info.IsSuicide) return;
        var (killer, target) = info.AttemptTuple;
        bool success = IsSuccessTarget(target);
        Logger.Info($"{target.GetNameWithRole()} のタスク完了数 {target.GetPlayerTaskState()?.CompletedTasksCount ?? 0} ({day}日目) → {(success ? "成功" : "通常")}", nameof(Krampus));
        Main.AllPlayerKillCooldown[killer.PlayerId] = success ? OptionSuccessKillCooldown.GetFloat() : OptionNormalKillCooldown.GetFloat();
        killer.SyncSettings(); // 次のキルクールを同期
    }

    public void OnMurderPlayerAsKiller(MurderInfo info)
    {
        if (info.IsSuicide || !OptionGiveAddon.GetBool()) return;
        var owned = Player.GetCustomSubRoles();
        var candidates = AddonOptions
            .Where(kv => kv.Value.GetBool() && !owned.Contains(kv.Key))
            .Select(kv => kv.Key)
            .ToArray();
        if (candidates.Length == 0) return;
        var addon = candidates[IRandom.Instance.Next(candidates.Length)];
        Player.RpcSetCustomRole(addon);
        Logger.Info($"{Player.GetNameWithRole()} に {addon} を付与", nameof(Krampus));
    }

    /// <summary>誰かがタスクを完了した時に呼ぶ(ホスト)。近くのクランプスに確率でキルフラッシュ</summary>
    public static void OnAnyCompleteTask(PlayerControl pc)
    {
        if (!AmongUsClient.Instance.AmHost || pc == null || Instances.Count == 0) return;
        var pos = pc.GetTruePosition();
        foreach (var krampus in Instances)
        {
            var me = krampus.Player;
            if (me == null || !me.IsAlive() || me.PlayerId == pc.PlayerId) continue;
            var range = BaseDetectDistance * OptionDetectRange.GetFloat();
            if (UnityEngine.Vector2.Distance(me.GetTruePosition(), pos) > range) continue;
            if (IRandom.Instance.Next(100) >= OptionDetectChance.GetInt()) continue;
            me.KillFlash();
            Logger.Info($"{me.GetNameWithRole()} が {pc.GetNameWithRole()} のタスク完了を検知", nameof(Krampus));
        }
    }
}
