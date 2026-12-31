using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Attributes;
using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Roles.Crewmate;

/// <summary>
/// シーフ / Thief (TOH_Zero・ネタ役)
/// 「君の持ち物はいただいた」
/// ・ほかの人の近くでペットを撫でると、その人から「ボタンの残数」「バフ属性」「デバフ属性」のどれかをランダムに盗む
/// ・設定の確率で「自爆」(自分が死ぬ)か「不発」(何も起きない)になる。盗めるものが無い相手は必ず不発
/// ・ラバーズなどの特別な属性は盗めない(盗めるのは普通のバフ属性・デバフ属性だけ)
/// ・盗んだボタンは、近くに誰もいない所でペットを撫でると使える(緊急会議)
/// ・盗まれた人は、そのぶん緊急ボタンを押せる回数が減る
/// </summary>
public sealed class Thief : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Thief),
            player => new Thief(player),
            CustomRoles.Thief,
            () => RoleTypes.Engineer,
            CustomRoleTypes.Crewmate,
            (int)Options.offsetId.CrewY + 2600,
            SetupOptionItem,
            "シーフ",
            "#263F69"
        );
    public Thief(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        buttons = 0;
        noticeText = "";
    }

    private static OptionItem OptionCooldown;
    private static OptionItem OptionSelfDestructRate;
    private static OptionItem OptionMisfireRate;
    enum OptionName
    {
        ThiefCooldown,
        ThiefSelfDestructRate,
        ThiefMisfireRate,
    }

    private static void SetupOptionItem()
    {
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 10, OptionName.ThiefCooldown, new(0f, 255f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSelfDestructRate = IntegerOptionItem.Create(RoleInfo, 11, OptionName.ThiefSelfDestructRate, new(0, 100, 5), 5, false)
            .SetValueFormat(OptionFormat.Percent);
        OptionMisfireRate = IntegerOptionItem.Create(RoleInfo, 12, OptionName.ThiefMisfireRate, new(0, 100, 5), 25, false)
            .SetValueFormat(OptionFormat.Percent);
    }

    /// <summary>盗まれた緊急ボタンの数(盗まれた人 → 数)</summary>
    private static readonly Dictionary<byte, int> stolenButtons = new();
    /// <summary>緊急ボタンを使った回数(ホストの画面の RemainingEmergencies がほかの人の分まで減るとは限らないので自分で数える)</summary>
    private static readonly Dictionary<byte, int> usedButtons = new();
    [GameModuleInitializer]
    public static void Init()
    {
        stolenButtons.Clear();
        usedButtons.Clear();
    }
    /// <summary>緊急会議が開かれた時に呼ぶ(ReportDeadBody)</summary>
    public static void OnEmergencyCalled(PlayerControl reporter)
    {
        if (reporter == null) return;
        if (usingStolenButton) { stolenButtonMeetingStarted = true; return; }
        usedButtons[reporter.PlayerId] = (usedButtons.TryGetValue(reporter.PlayerId, out var n) ? n : 0) + 1;
    }

    /// <summary>シーフが盗んだボタンで緊急会議を開いている最中(自分のボタンとは数えない)</summary>
    private static bool usingStolenButton;
    private static bool stolenButtonMeetingStarted;
    /// <summary>盗んだボタンの数(ペットで使える)</summary>
    private int buttons;
    /// <summary>盗んだ結果(名前の下に少しの間だけ出す)</summary>
    private string noticeText;
    private int noticeId;

    // ───── ボタン ─────
    /// <summary>その人が今押せる緊急ボタンの数(盗まれたぶんを引く)</summary>
    private static int ButtonsLeft(PlayerControl pc)
    {
        var left = Mathf.Min(pc.RemainingEmergencies,
            Main.NormalOptions.NumEmergencyMeetings - (usedButtons.TryGetValue(pc.PlayerId, out var used) ? used : 0));
        return left - (stolenButtons.TryGetValue(pc.PlayerId, out var n) ? n : 0);
    }

    /// <summary>ボタンを全部盗まれていて、緊急会議を開けないか(ReportDeadBody から呼ぶ)</summary>
    public static bool CannotCallEmergency(PlayerControl pc)
        => pc != null && !usingStolenButton && stolenButtons.ContainsKey(pc.PlayerId) && ButtonsLeft(pc) <= 0;

    // ───── ペット ─────
    public override bool UsePetAbility => Player.IsAlive();
    public override float PetCooldown => OptionCooldown.GetFloat();
    public override void OnPet()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return;
        var target = Player.GetPlayersInAbilityRangeSorted(pc => pc.IsAlive() && pc.PlayerId != Player.PlayerId && !pc.Is(CustomRoles.GM))
            .FirstOrDefault();
        if (target == null)
        {
            // 近くに誰もいない: 盗んだボタンがあれば緊急会議。無ければ何もしない(クールダウンも使わない)
            if (buttons > 0 && !Utils.IsActiveDontOpenMeetingSabotage(out _))
            {
                Logger.Info($"{Player.GetNameWithRole()} : 盗んだボタンで緊急会議 (残り{buttons - 1})", nameof(Thief));
                usingStolenButton = true;
                stolenButtonMeetingStarted = false;
                try { Player.ReportDeadBody(null); }
                finally { usingStolenButton = false; }
                // 会議が開けた時だけ減らす(ニートの設定などで止められた時は減らさない)
                if (stolenButtonMeetingStarted) buttons--;
                else PetAbility.KeepCooldown = true;
            }
            else PetAbility.KeepCooldown = true;
            return;
        }

        var roll = IRandom.Instance.Next(100);
        var selfDestruct = OptionSelfDestructRate.GetInt();
        if (roll < selfDestruct)
        {
            Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} から盗もうとして自爆", nameof(Thief));
            MyState.DeathReason = CustomDeathReason.Suicide;
            Player.RpcMurderPlayer(Player);
            return;
        }
        if (roll < selfDestruct + OptionMisfireRate.GetInt() || !TrySteal(target))
        {
            Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} から盗もうとして不発", nameof(Thief));
            ShowNotice(Utils.ColorString(Color.gray, "不発…何も盗めなかった"));
        }
    }

    /// <summary>盗めるものからランダムに 1 つ盗む。盗めるものが無ければ false</summary>
    private bool TrySteal(PlayerControl target)
    {
        var mine = Player.GetCustomSubRoles();
        var theirs = target.GetCustomSubRoles();
        var buffs = theirs.Where(r => r.IsBuffAddOn() && !mine.Contains(r)).ToList();
        var debuffs = theirs.Where(r => r.IsDebuffAddOn() && !mine.Contains(r)).ToList();
        var kinds = new List<int>();
        if (ButtonsLeft(target) > 0) kinds.Add(0);
        if (buffs.Count > 0) kinds.Add(1);
        if (debuffs.Count > 0) kinds.Add(2);
        if (kinds.Count == 0) return false;

        var targetName = Utils.ColorString(Palette.PlayerColors[target.Data.DefaultOutfit.ColorId], target.Data.PlayerName);
        switch (kinds[IRandom.Instance.Next(kinds.Count)])
        {
            case 0:
                stolenButtons[target.PlayerId] = (stolenButtons.TryGetValue(target.PlayerId, out var n) ? n : 0) + 1;
                buttons++;
                Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} からボタンを盗んだ (残り{ButtonsLeft(target)})", nameof(Thief));
                ShowNotice($"{targetName}から{Utils.ColorString(RoleInfo.RoleColor, "ボタン")}を盗んだ！");
                break;
            case 1:
                StealAddOn(target, buffs[IRandom.Instance.Next(buffs.Count)]);
                break;
            case 2:
                StealAddOn(target, debuffs[IRandom.Instance.Next(debuffs.Count)]);
                break;
        }
        return true;
    }

    private void StealAddOn(PlayerControl target, CustomRoles role)
    {
        MoveAddOn(target, Player, role);
        Logger.Info($"{Player.GetNameWithRole()} : {target.GetNameWithRole()} から {role} を盗んだ", nameof(Thief));
        var targetName = Utils.ColorString(Palette.PlayerColors[target.Data.DefaultOutfit.ColorId], target.Data.PlayerName);
        ShowNotice($"{targetName}から{Utils.ColorString(Utils.GetRoleColor(role), Utils.GetRoleName(role))}を盗んだ！");
    }

    /// <summary>属性を from から to に移す</summary>
    private static void MoveAddOn(PlayerControl from, PlayerControl to, CustomRoles role)
    {
        // ガーディング: まだガードを使っていなければ、ガードも一緒に移す
        var hadGuard = role == CustomRoles.Guarding && AddOns.Common.Guarding.GuardingList.Contains(from.PlayerId);

        PlayerState.GetByPlayerId(from.PlayerId).RemoveSubRole(role);
        RemoveFromAddOnList(role, from.PlayerId);
        to.RpcSetCustomRole(role);
        CustomRoleManager.SubRoleAdd(to.PlayerId, role); // 属性のクラスの持ち主の一覧にも入れないと、盗んだ属性が効かない

        if (role == CustomRoles.Guarding)
        {
            AddOns.Common.Guarding.GuardingList.Remove(from.PlayerId);
            if (!hadGuard) AddOns.Common.Guarding.GuardingList.Remove(to.PlayerId);
        }
        from.MarkDirtySettings();
        to.MarkDirtySettings();
        Utils.NotifyRoles();
    }

    /// <summary>属性のクラスの持ち主の一覧(playerIdList)から外す</summary>
    internal static void RemoveFromAddOnList(CustomRoles role, byte playerId)
    {
        try
        {
            var type = typeof(Thief).Assembly.GetType($"TownOfHostZero.Roles.AddOns.Common.{role}");
            var field = type?.GetField("playerIdList", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (field?.GetValue(null) is List<byte> list) list.Remove(playerId);
            else Logger.Warn($"{role} の持ち主の一覧が見つからなかった", nameof(Thief));
        }
        catch (System.Exception ex)
        {
            Logger.Warn($"{role} の持ち主の一覧から外せなかった: {ex.Message}", nameof(Thief));
        }
    }

    // ───── 表示 ─────
    private void ShowNotice(string text)
    {
        noticeText = text;
        var id = ++noticeId;
        Utils.NotifyRoles(SpecifySeer: Player);
        _ = new LateTask(() =>
        {
            if (id != noticeId) return;
            noticeText = "";
            if (Player != null) Utils.NotifyRoles(SpecifySeer: Player);
        }, 5f, "Thief.Notice");
    }

    public override void OnStartMeeting() => noticeText = "";

    public override string GetProgressText(bool comms = false)
        => buttons > 0 ? Utils.ColorString(RoleInfo.RoleColor, $"[ボタン{buttons}]") : "";

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer != Player || seen != Player || isForMeeting || noticeText == "") return "";
        return noticeText;
    }
}
