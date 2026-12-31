using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Attributes;
using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Roles.Crewmate;

/// <summary>
/// ファイブスター / Five Star (TOH_Zero・クルー陣営)「あなたに最高の料理をお届け！」
/// ・設定数のタスクを終えるごとに料理を 1 つ作る(試合中に作れるのは設定数まで)
/// ・会議で自投票すると、持っている料理を全部、ランダムな人(自分以外の生きている人)に配る(自投票は数えず、もう一度投票できる)
/// ・料理を受け取った人には、1〜5 の中の並んだ数字(設定の個数。3 つなら 1,2,3 / 2,3,4 / 3,4,5 のどれか)と、
///   それぞれの数字に対応するプレイヤーが知らされる(例: 「★2 = 赤」「★3 = 青」「★4 = 緑」)
///   その中の 1 人に投票すると、その数字がそのまま星の数になる(採点の投票は数えず、もう一度投票できる)
///   受け取った時にもう投票していたら、次の会議で採点する
/// ・採点の結果「ファイブスターに星○つ！」が知らされ、星の数でファイブスターに属性が付く
///   ★1: デバフ 2 つ / ★2: デバフ 1 つ / ★3: なし / ★4: バフ 1 つ / ★5: バフ 2 つ
/// ・設定で、星ごとに付く属性を選べる(付与する属性を制限する → 星○つの時 → 属性ごとにオン/オフ)
/// </summary>
public sealed class FiveStar : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(FiveStar),
            player => new FiveStar(player),
            CustomRoles.FiveStar,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            (int)Options.offsetId.CrewY + 3500,
            SetupOptionItem,
            "ファイブスター",
            "#ff9f43"
        );
    public FiveStar(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        dishes = 0;
        created = 0;
        tasksSinceDish = 0;
        Instances.Add(this);
    }
    public override void OnDestroy() => Instances.Remove(this);

    private static OptionItem OptionTasksPerDish;
    private static OptionItem OptionMaxDishes;
    private static OptionItem OptionChoices;
    private static OptionItem OptionAllowDuplicate;
    private static OptionItem OptionAnnounceResult;
    private static OptionItem OptionAnnounceAddOns;
    private static OptionItem OptionRestrict;
    /// <summary>星の数(1・2・4・5) → その星の時の設定(制限するか, 属性ごとの設定)</summary>
    private static readonly Dictionary<int, (OptionItem on, Dictionary<CustomRoles, OptionItem> addOns)> StarOptions = new();
    enum OptionName
    {
        FiveStarTasksPerDish,
        FiveStarMaxDishes,
        FiveStarChoices,
        FiveStarAllowDuplicate,
        FiveStarAnnounceResult,
        FiveStarAnnounceAddOns,
        FiveStarRestrict,
        FiveStarStar1,
        FiveStarStar2,
        FiveStarStar4,
        FiveStarStar5,
        FiveStarGive,
    }

    /// <summary>星ごとの属性の一覧。順番を変えると設定 ID がずれるので、足す時は最後に足す</summary>
    private static readonly CustomRoles[] DebuffList =
    {
        CustomRoles.Sunglasses, CustomRoles.Clumsy, CustomRoles.InfoPoor, CustomRoles.NonReport, CustomRoles.Explode,
    };
    private static readonly CustomRoles[] BuffList =
    {
        CustomRoles.AddWatch, CustomRoles.AddLight, CustomRoles.AddSeer, CustomRoles.Autopsy, CustomRoles.Revenger,
        CustomRoles.Management, CustomRoles.Sending, CustomRoles.TieBreaker, CustomRoles.Loyalty, CustomRoles.PlusVote,
        CustomRoles.Guarding, CustomRoles.AddBait, CustomRoles.Refusing, CustomRoles.Revealer, CustomRoles.Infinity,
    };

    private static void SetupOptionItem()
    {
        OptionTasksPerDish = IntegerOptionItem.Create(RoleInfo, 10, OptionName.FiveStarTasksPerDish, new(1, 10, 1), 2, false)
            .SetValueFormat(OptionFormat.Pieces);
        OptionMaxDishes = IntegerOptionItem.Create(RoleInfo, 11, OptionName.FiveStarMaxDishes, new(1, 10, 1), 5, false)
            .SetValueFormat(OptionFormat.Pieces);
        OptionChoices = IntegerOptionItem.Create(RoleInfo, 12, OptionName.FiveStarChoices, new(2, 5, 1), 3, false);
        OptionAllowDuplicate = BooleanOptionItem.Create(RoleInfo, 13, OptionName.FiveStarAllowDuplicate, false, false);
        OptionAnnounceResult = BooleanOptionItem.Create(RoleInfo, 14, OptionName.FiveStarAnnounceResult, true, false);
        OptionAnnounceAddOns = BooleanOptionItem.Create(RoleInfo, 15, OptionName.FiveStarAnnounceAddOns, true, false);
        OptionRestrict = BooleanOptionItem.Create(RoleInfo, 16, OptionName.FiveStarRestrict, false, false);
        StarOptions.Clear();
        // ID: 星1 = 20〜, 星2 = 30〜, 星4 = 40〜, 星5 = 60〜 (属性ごとの設定は、星の設定の次の番号から)
        AddStar(1, 20, OptionName.FiveStarStar1, DebuffList);
        AddStar(2, 30, OptionName.FiveStarStar2, DebuffList);
        AddStar(4, 40, OptionName.FiveStarStar4, BuffList);
        AddStar(5, 60, OptionName.FiveStarStar5, BuffList);
    }
    private static void AddStar(int star, int idOffset, OptionName name, CustomRoles[] list)
    {
        var on = BooleanOptionItem.Create(RoleInfo.ConfigId + idOffset, name, false, RoleInfo.Tab, false).SetParent(OptionRestrict);
        var addOns = new Dictionary<CustomRoles, OptionItem>();
        var id = idOffset + 1;
        foreach (var role in list)
        {
            var opt = BooleanOptionItem.Create(RoleInfo.ConfigId + id++, OptionName.FiveStarGive + "%role%", true, RoleInfo.Tab, false).SetParent(on);
            opt.ReplacementDictionary = new() { ["%role%"] = Utils.ColorString(Utils.GetRoleColor(role), Utils.GetRoleName(role)) };
            addOns[role] = opt;
        }
        StarOptions[star] = (on, addOns);
    }

    private static readonly List<FiveStar> Instances = new();
    private static readonly string Title = Utils.ColorString(RoleInfo.RoleColor, "【ファイブスター】");

    /// <summary>まだ採点されていない料理(受け取った人ごと)</summary>
    private sealed class Dish
    {
        public byte EaterId;
        /// <summary>今の会議での選択肢(投票先, 星の下限, 星の上限)</summary>
        public List<(byte id, int lo, int hi)> Choices = new();
    }

    private int dishes;
    private int created;
    private int tasksSinceDish;
    private readonly List<Dish> pending = new();

    [GameModuleInitializer]
    public static void Init() => Instances.Clear();

    // ───── 料理を作る ─────
    public override bool OnCompleteTask()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || created >= OptionMaxDishes.GetInt()) return true;
        tasksSinceDish++;
        if (tasksSinceDish >= OptionTasksPerDish.GetInt())
        {
            tasksSinceDish = 0;
            dishes++;
            created++;
            Logger.Info($"{Player.GetNameWithRole()} : 料理を作った (持っている{dishes}・作った{created})", nameof(FiveStar));
        }
        return true;
    }

    // ───── 会議 ─────
    public override void OnStartMeeting()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        // 採点されていない料理は、この会議の選択肢を作り直して知らせる(前の会議の選択肢の人が死んでいることがあるので)
        pending.RemoveAll(d => Utils.GetPlayerById(d.EaterId) is not { } eater || !eater.IsAlive());
        // 新しい選択肢を知らせるまでは、前の会議の選択肢で採点しない
        foreach (var dish in pending) dish.Choices.Clear();
        _ = new LateTask(() =>
        {
            if (!GameStates.IsMeeting) return;
            foreach (var dish in pending.ToArray())
                SendChoices(dish);
            if (Player != null && Player.IsAlive() && dishes > 0)
                Utils.SendMessageAutoSplit($"料理を{dishes}つ持っています。自投票すると、ランダムな人に全部配ります。", true, Title, Player.PlayerId);
        }, 5f, "FiveStar.MeetingNotice");
    }

    public override bool CheckVoteAsVoter(PlayerControl votedFor)
    {
        if (votedFor == null || votedFor.PlayerId != Player.PlayerId || !Player.IsAlive()) return true;
        // 自投票: 料理を配る(自投票は数えない)
        if (dishes <= 0)
        {
            Utils.SendMessageAutoSplit("配る料理がありません。もう一度投票してください。", true, Title, Player.PlayerId);
            return false;
        }
        Serve();
        return false;
    }

    /// <summary>持っている料理を全部、ランダムな人に配る</summary>
    private void Serve()
    {
        var allowDup = OptionAllowDuplicate.GetBool();
        var candidates = Main.AllAlivePlayerControls
            .Where(p => p.PlayerId != Player.PlayerId && !p.Is(CustomRoles.GM))
            .Where(p => allowDup || pending.All(d => d.EaterId != p.PlayerId))
            .ToList();
        var served = new List<string>();
        while (dishes > 0 && candidates.Count > 0)
        {
            var eater = candidates[IRandom.Instance.Next(candidates.Count)];
            if (!allowDup) candidates.Remove(eater);
            dishes--;
            var dish = new Dish { EaterId = eater.PlayerId };
            pending.Add(dish);
            served.Add(eater.GetRealName(true));
            Logger.Info($"{Player.GetNameWithRole()} : {eater.GetNameWithRole()} に料理を配った", nameof(FiveStar));
            SendChoices(dish);
        }
        var msg = served.Count > 0 ? $"料理を{served.Count}人に配りました！" : "料理を配れる人がいませんでした。";
        if (dishes > 0) msg += $"\n(残りの料理{dishes}つは次の会議で配れます)";
        Utils.SendMessageAutoSplit(msg + "\nもう一度投票してください。", true, Title, Player.PlayerId);
        Utils.NotifyRoles(isForMeeting: true, SpecifySeer: Player, NoCache: true);
    }

    /// <summary>選択肢を作り直して、食べた人に知らせる</summary>
    private void SendChoices(Dish dish)
    {
        var eater = Utils.GetPlayerById(dish.EaterId);
        if (eater == null || !eater.IsAlive()) return;
        var others = Main.AllAlivePlayerControls
            .Where(p => p.PlayerId != eater.PlayerId && !p.Is(CustomRoles.GM))
            .OrderBy(_ => IRandom.Instance.Next(int.MaxValue))
            .ToList();
        var n = Mathf.Min(OptionChoices.GetInt(), others.Count);
        dish.Choices.Clear();
        if (n <= 0) return;
        // 1〜5 の中の並んだ n 個の数字(3 個なら 1〜3・2〜4・3〜5 のどれか)。数字ごとに違う人を割り当てる
        var first = 1 + IRandom.Instance.Next(5 - n + 1);
        for (var i = 0; i < n; i++)
            dish.Choices.Add((others[i].PlayerId, first + i, first + i));

        var sb = new StringBuilder("ファイブスターの料理が届いた！味を採点しよう。\n付けたい星の数の人に投票してください(採点の投票は数えないので、もう一度投票できます)。\n");
        foreach (var (id, lo, hi) in dish.Choices)
        {
            var pc = Utils.GetPlayerById(id);
            if (pc == null) continue;
            var name = Utils.ColorString(Palette.PlayerColors[pc.Data.DefaultOutfit.ColorId], pc.Data.PlayerName);
            sb.Append('\n').Append(Utils.ColorString(RoleInfo.RoleColor, $"★{lo}")).Append(" … ").Append(name);
        }
        Utils.SendMessageAutoSplit(sb.ToString(), true, Title, eater.PlayerId);
    }

    /// <summary>
    /// 採点の投票か調べる(MeetingHudPatch.CastVotePatch から呼ぶ)。採点したら false(その投票は数えない)
    /// </summary>
    public static bool CheckVote(PlayerControl voter, PlayerControl votedFor)
    {
        if (!AmongUsClient.Instance.AmHost || voter == null || votedFor == null || !voter.IsAlive()) return true;
        try
        {
            foreach (var fs in Instances.ToArray())
            {
                var dish = fs.pending.FirstOrDefault(d => d.EaterId == voter.PlayerId && d.Choices.Any(c => c.id == votedFor.PlayerId));
                if (dish == null) continue;
                var (_, stars, _) = dish.Choices.First(c => c.id == votedFor.PlayerId);
                fs.pending.Remove(dish);
                fs.Grade(voter, stars);
                return false;
            }
        }
        catch (System.Exception ex) { Modules.MatchErrors.Report("ファイブスターの採点", ex); } // 失敗しても投票は普通に数える
        return true;
    }

    private void Grade(PlayerControl grader, int stars)
    {
        Logger.Info($"{grader.GetNameWithRole()} が {Player.GetNameWithRole()} の料理を採点: 星{stars}", nameof(FiveStar));
        var starText = Utils.ColorString(RoleInfo.RoleColor, new string('★', stars) + new string('☆', 5 - stars));
        var result = $"ファイブスターに星{stars}つ！\n{starText}";
        if (OptionAnnounceResult.GetBool()) Utils.SendMessageAutoSplit(result, true, Title);
        else
        {
            Utils.SendMessageAutoSplit(result, true, Title, grader.PlayerId);
            Utils.SendMessageAutoSplit(result, true, Title, Player.PlayerId);
        }
        Utils.SendMessageAutoSplit("採点しました。もう一度投票してください。", true, Title, grader.PlayerId);

        var given = GiveAddOns(stars);
        if (OptionAnnounceAddOns.GetBool() && Player.IsAlive())
        {
            var text = given.Count == 0
                ? "属性は付きませんでした。"
                : "属性が付きました: " + string.Join("・", given.Select(r => Utils.ColorString(Utils.GetRoleColor(r), Utils.GetRoleName(r))));
            Utils.SendMessageAutoSplit(text, true, Title, Player.PlayerId);
        }
        Utils.NotifyRoles(isForMeeting: true, NoCache: true);
    }

    /// <summary>星の数で属性を付ける。付けた属性を返す</summary>
    private List<CustomRoles> GiveAddOns(int stars)
    {
        var given = new List<CustomRoles>();
        if (!Player.IsAlive()) return given;
        var (count, list) = stars switch
        {
            1 => (2, DebuffList),
            2 => (1, DebuffList),
            4 => (1, BuffList),
            5 => (2, BuffList),
            _ => (0, System.Array.Empty<CustomRoles>()),
        };
        if (count == 0) return given;
        var restricted = OptionRestrict.GetBool() && StarOptions.TryGetValue(stars, out var so) && so.on.GetBool();
        var pool = list
            .Where(r => !Player.Is(r) && !Modules.JokeRoles.IsDisabled(r))
            .Where(r => !restricted || StarOptions[stars].addOns[r].GetBool())
            .ToList();
        for (var i = 0; i < count && pool.Count > 0; i++)
        {
            var role = pool[IRandom.Instance.Next(pool.Count)];
            pool.Remove(role);
            Player.RpcSetCustomRole(role);
            CustomRoleManager.SubRoleAdd(Player.PlayerId, role); // 属性のクラスにも登録しないと効かない
            given.Add(role);
            Logger.Info($"{Player.GetNameWithRole()} : {role} が付いた", nameof(FiveStar));
        }
        Player.MarkDirtySettings();
        return given;
    }

    public override string GetProgressText(bool comms = false)
    {
        var left = OptionMaxDishes.GetInt() - created;
        return Utils.ColorString(dishes > 0 ? RoleInfo.RoleColor : Color.gray, $"[料理{dishes}]") + (left <= 0 ? "" : Utils.ColorString(Color.gray, $"(あと{left})"));
    }
}
