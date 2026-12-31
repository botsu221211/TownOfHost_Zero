using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;

using TownOfHostZero.Modules;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Impostor;

/// <summary>
/// ヘイトキラー / HateKiller (TownOfHost_L から移植。もとは TownOfHost-Pko の役職)「疑心こそが力となる」
/// ・会議で自分に入った票 1 票につき、次のターンのキルクールが設定の秒数だけ短くなる(下限あり)
/// ・短くなるのは 1 ターンだけ。次の会議が始まると元に戻る
/// ・仲間のインポスターの票・自分の票は、設定をオンにしないと数えない
/// </summary>
public sealed class HateKiller : RoleBase, IImpostor
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(HateKiller),
            player => new HateKiller(player),
            CustomRoles.HateKiller,
            () => RoleTypes.Impostor,
            CustomRoleTypes.Impostor,
            (int)Options.offsetId.ImpY + 4000,
            SetupOptionItem,
            "ヘイトキラー"
        );
    public HateKiller(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        killCooldown = OptionKillCooldown.GetFloat();
    }

    private static OptionItem OptionKillCooldown;
    private static OptionItem OptionDecrease;
    private static OptionItem OptionMinimum;
    private static OptionItem OptionCountImpostorVotes;
    private static OptionItem OptionCountSelfVotes;
    private enum OptionName
    {
        HateKillerDecreaseKillCool,
        HateKillerMinimumKillCool,
        HateKillerCountImpostorVotes,
        HateKillerCountSelfVotes,
    }

    /// <summary>今のターンのキルクール</summary>
    private float killCooldown;

    private static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 35f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionDecrease = FloatOptionItem.Create(RoleInfo, 11, OptionName.HateKillerDecreaseKillCool, new(0.5f, 180f, 0.5f), 4f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionMinimum = FloatOptionItem.Create(RoleInfo, 12, OptionName.HateKillerMinimumKillCool, new(0.5f, 180f, 0.5f), 15f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCountImpostorVotes = BooleanOptionItem.Create(RoleInfo, 13, OptionName.HateKillerCountImpostorVotes, false, false);
        OptionCountSelfVotes = BooleanOptionItem.Create(RoleInfo, 14, OptionName.HateKillerCountSelfVotes, false, false);
    }

    public float CalculateKillCooldown() => killCooldown;

    // 短くなるのは 1 ターンだけ
    public override void OnStartMeeting() => SetCooldown(OptionKillCooldown.GetFloat());

    private void SetCooldown(float value)
    {
        killCooldown = value;
        if (!AmongUsClient.Instance.AmHost) return;
        Player.ResetKillCooldown();
        Player.SyncSettings();
    }

    /// <summary>会議の結果が出た時に呼ぶ(ホストのみ)</summary>
    public static void OnMeetingEnd(IReadOnlyDictionary<byte, MeetingVoteManager.VoteData> allVotes)
    {
        foreach (var role in CustomRoleManager.AllActiveRoles.Values.OfType<HateKiller>().ToArray())
            MatchErrors.RunRole(role, "会議の票でキルクールを短くする処理", () => role.ApplyVotes(allVotes));
    }

    private void ApplyVotes(IReadOnlyDictionary<byte, MeetingVoteManager.VoteData> allVotes)
    {
        if (!Player.IsAlive()) return;
        var votes = allVotes.Values
            .Where(v => v.VotedFor == Player.PlayerId && !PlayerState.GetByPlayerId(v.Voter).IsDead && Counts(v.Voter))
            .Sum(v => v.NumVotes)
            // イビルアントの能力の票
            + EvilAnt.BonusVotes().Where(b => b.target == Player.PlayerId && Counts(b.voter)).Sum(b => b.votes);
        if (votes <= 0) return;

        var normal = OptionKillCooldown.GetFloat();
        // 下限が普段のキルクールより長い設定でも、普段より長くはしない
        var minimum = System.Math.Min(OptionMinimum.GetFloat(), normal);
        SetCooldown(System.Math.Max(normal - votes * OptionDecrease.GetFloat(), minimum));
        Logger.Info($"{Player.GetNameWithRole()} : {votes}票で、次のターンのキルクールは {killCooldown}秒", nameof(HateKiller));
    }

    /// <summary>この人の票を数えるか</summary>
    private bool Counts(byte voter)
        => voter == Player.PlayerId ? OptionCountSelfVotes.GetBool()
            : OptionCountImpostorVotes.GetBool() || Utils.GetPlayerById(voter)?.Is(CustomRoleTypes.Impostor) != true;
}
