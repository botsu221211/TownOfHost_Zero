using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;
using TownOfHostZero.Roles.Neutral;

namespace TownOfHostZero.Roles.Crewmate;

/// <summary>
/// マスターシェリフ / Master Sheriff (TOH_Zero・ネタ役)「敵を撃ち抜きその裏を暴け」
/// ・シェリフと同じく、自分の画面でだけインポスターになってキルできるクルー。タスクは無い
/// ・設定で、キルガード(ガーディング・メディック・番犬・シールドマスターなど)を全部貫通する
/// ・設定で、キルした相手の役職が分かる(名前の上に出る・チャットでも知らせる)
/// ・クルーメイトをキルしようとすると自分が死ぬ(死因: 誤爆)。設定でクルーもキルできる
/// ・設定で、試合の始めに自分に属性(デバフ)が付く
/// </summary>
public sealed class MasterSheriff : RoleBase, IKiller, ISchrodingerCatOwner
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(MasterSheriff),
            player => new MasterSheriff(player),
            CustomRoles.MasterSheriff,
            () => RoleTypes.Impostor,
            CustomRoleTypes.Crewmate,
            (int)Options.offsetId.CrewSheriff + 400,
            SetupOptionItem,
            "マスターシェリフ",
            "#e0a100",
            isDesyncImpostor: true,
            introSound: () => GetIntroSound(RoleTypes.Crewmate)
        );
    public MasterSheriff(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.False
    )
    {
        shotsLeft = OptionShotLimit.GetInt();
    }

    private static OptionItem OptionKillCooldown;
    private static OptionItem OptionShotLimit;
    private static OptionItem OptionCanVent;
    private static OptionItem OptionPierceGuard;
    private static OptionItem OptionKnowRole;
    private static OptionItem OptionCanKillCrew;
    private static OptionItem OptionGiveAddOns;
    /// <summary>付ける属性(デバフ)ごとの設定</summary>
    private static readonly Dictionary<CustomRoles, OptionItem> AddOnOptions = new();
    enum OptionName
    {
        MasterSheriffShotLimit,
        MasterSheriffCanVent,
        MasterSheriffPierceGuard,
        MasterSheriffKnowRole,
        MasterSheriffCanKillCrew,
        MasterSheriffGiveAddOns,
        MasterSheriffGive,
    }

    private int shotsLeft;
    /// <summary>キルした相手(役職が分かる)</summary>
    private readonly HashSet<byte> shotIds = new();
    private static readonly string Title = Utils.ColorString(RoleInfo.RoleColor, "【マスターシェリフ】");

    private static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 40f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionShotLimit = IntegerOptionItem.Create(RoleInfo, 11, OptionName.MasterSheriffShotLimit, new(1, 15, 1), 3, false)
            .SetValueFormat(OptionFormat.Times);
        OptionCanVent = BooleanOptionItem.Create(RoleInfo, 12, OptionName.MasterSheriffCanVent, true, false);
        OptionPierceGuard = BooleanOptionItem.Create(RoleInfo, 13, OptionName.MasterSheriffPierceGuard, true, false);
        OptionKnowRole = BooleanOptionItem.Create(RoleInfo, 14, OptionName.MasterSheriffKnowRole, true, false);
        OptionCanKillCrew = BooleanOptionItem.Create(RoleInfo, 15, OptionName.MasterSheriffCanKillCrew, false, false);
        OptionGiveAddOns = BooleanOptionItem.Create(RoleInfo, 16, OptionName.MasterSheriffGiveAddOns, false, false);
        AddOnOptions.Clear();
        var id = 20;
        foreach (var addOn in GiveCandidates)
        {
            var opt = BooleanOptionItem.Create(RoleInfo.ConfigId + id++, OptionName.MasterSheriffGive + "%role%", true, RoleInfo.Tab, false)
                .SetParent(OptionGiveAddOns);
            opt.ReplacementDictionary = new() { ["%role%"] = Utils.ColorString(Utils.GetRoleColor(addOn), Utils.GetRoleName(addOn)) };
            AddOnOptions[addOn] = opt;
        }
    }
    /// <summary>付けられる属性。順番を変えると設定 ID がずれるので、足す時は最後に足す</summary>
    private static readonly CustomRoles[] GiveCandidates =
    {
        CustomRoles.Sunglasses,
        CustomRoles.Clumsy,
        CustomRoles.InfoPoor,
        CustomRoles.NonReport,
        CustomRoles.Explode,
    };

    public override void Add()
    {
        if (!AmongUsClient.Instance.AmHost || !OptionGiveAddOns.GetBool()) return;
        // ここで付けた属性は、このすぐ後の CustomRoleManager.CreateInstance が有効にする(SubRoleAdd)
        foreach (var (addOn, opt) in AddOnOptions)
        {
            if (!opt.GetBool() || Modules.JokeRoles.IsDisabled(addOn) || Player.Is(addOn)) continue;
            MyState.SetSubRole(addOn);
            ExtendedPlayerControl.RpcSetCustomRole(Player.PlayerId, addOn);
            Logger.Info($"{Player.GetNameWithRole()} : {addOn} を付けた", nameof(MasterSheriff));
        }
    }

    public SchrodingerCat.TeamType SchrodingerCatChangeTo => SchrodingerCat.TeamType.Crew;
    public void OnSchrodingerCatKill(SchrodingerCat schrodingerCat)
    {
        if (SchrodingerCat.ConsumeBullet) shotsLeft--;
    }

    public float CalculateKillCooldown() => CanUseKillButton() ? OptionKillCooldown.GetFloat() : 0f;
    public bool CanUseKillButton() => Player.IsAlive() && shotsLeft > 0;
    public bool CanUseImpostorVentButton() => OptionCanVent.GetBool();
    public bool CanUseSabotageButton() => false;
    public override void ApplyGameOptions(IGameOptions opt) => opt.SetVision(false);

    /// <summary>このキルがマスターシェリフの貫通キルか(CustomRoleManager.RunGuards から呼ぶ)</summary>
    public static bool PiercesGuards(MurderInfo info)
        => info != null && !info.IsSuicide && info.AttemptKiller?.GetRoleClass() is MasterSheriff ms
            && ms.shotsLeft > 0 && OptionPierceGuard.GetBool();

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (!Is(info.AttemptKiller) || info.IsSuicide || !info.CanKill) return;
        var (killer, target) = info.AttemptTuple;
        if (shotsLeft <= 0)
        {
            info.DoKill = false;
            return;
        }
        shotsLeft--;
        Logger.Info($"{killer.GetNameWithRole()} => {target.GetNameWithRole()} (残り{shotsLeft}発)", nameof(MasterSheriff));
        if (!CanKill(target))
        {
            // 先にキルを止めてから自滅する(死んだ人のキルが続くと切断されることがある)
            info.DoKill = false;
            MyState.DeathReason = CustomDeathReason.Misfire;
            killer.RpcMurderPlayer(killer);
            return;
        }
        if (OptionKnowRole.GetBool())
        {
            shotIds.Add(target.PlayerId);
            var role = target.GetCustomRole();
            Utils.SendMessageAutoSplit($"{target.GetRealName(true)} の役職は {Utils.ColorString(Utils.GetRoleColor(role), Utils.GetRoleName(role))} だった。", true, Title, Player.PlayerId);
        }
        killer.ResetKillCooldown();
    }

    /// <summary>撃ってよい相手か(クルー陣営は設定でだけ)</summary>
    private static bool CanKill(PlayerControl target)
    {
        if (target.GetRoleClass() is SchrodingerCat cat)
            return cat.Team != SchrodingerCat.TeamType.Crew || OptionCanKillCrew.GetBool();
        return target.GetCustomRole().GetCustomRoleTypes() != CustomRoleTypes.Crewmate || OptionCanKillCrew.GetBool();
    }

    public override void OverrideDisplayRoleNameAsSeer(PlayerControl seen, bool isMeeting, ref bool enabled, ref string roleText)
    {
        if (seen != null && shotIds.Contains(seen.PlayerId)) enabled = true;
    }

    public override string GetProgressText(bool comms = false)
        => Utils.ColorString(CanUseKillButton() ? RoleInfo.RoleColor : Color.gray, $"〈{shotsLeft}〉");
}
