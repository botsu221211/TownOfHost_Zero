using System.Collections.Generic;
using AmongUs.GameOptions;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Roles.Crewmate;

public sealed class Accuser : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Accuser),
            player => new Accuser(player),
            CustomRoles.Accuser,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            (int)Options.offsetId.CrewY + 2900,
            SetupOptionItem,
            "糾弾者",
            "#9e8c5a"
        );

    public Accuser(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        usesLeft = OptionUses.GetInt();
        selecting = false;
        Instances.Add(this);
        if (Instances.Count == 1)
        {
            KillerIds.Clear();
            CustomRoleManager.OnMurderPlayerOthers.Add(OnMurderPlayerOthers);
        }
    }

    public override void OnDestroy()
    {
        Instances.Remove(this);
        if (Instances.Count == 0)
        {
            CustomRoleManager.OnMurderPlayerOthers.Remove(OnMurderPlayerOthers);
            KillerIds.Clear();
        }
    }

    private static OptionItem OptionUses;
    private static OptionItem OptionDieOnFail;
    enum OptionName
    {
        AccuserUses,
        AccuserDieOnFail,
    }

    private static void SetupOptionItem()
    {
        OptionUses = IntegerOptionItem.Create(RoleInfo, 10, OptionName.AccuserUses, new(1, 99, 1), 2, false);
        OptionDieOnFail = BooleanOptionItem.Create(RoleInfo, 11, OptionName.AccuserDieOnFail, false, false);
    }

    private static readonly List<Accuser> Instances = new();
    private static readonly HashSet<byte> KillerIds = new();
    private static readonly string Title = Utils.ColorString(RoleInfo.RoleColor, Translator.GetString("AccuserTitle"));

    private int usesLeft;
    private bool selecting;

    private static void OnMurderPlayerOthers(MurderInfo info)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        var (killer, target) = info.AttemptTuple;
        if (target == null) return;
        if (killer == null || killer.PlayerId == target.PlayerId)
        {
            var real = PlayerState.GetByPlayerId(target.PlayerId)?.RealKiller ?? (System.DateTime.MinValue, byte.MaxValue);
            if (real.Item1 != System.DateTime.MinValue && real.Item2 != byte.MaxValue && real.Item2 != target.PlayerId)
            {
                var realKiller = Utils.GetPlayerById(real.Item2);
                if (realKiller != null) killer = realKiller;
            }
        }
        if (killer == null || killer.PlayerId == target.PlayerId) return;
        KillerIds.Add(killer.PlayerId);
    }

    public override void OnStartMeeting()
    {
        selecting = false;
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || usesLeft <= 0) return;
        _ = new LateTask(() =>
        {
            if (!GameStates.IsMeeting || Player == null || !Player.IsAlive() || usesLeft <= 0) return;
            Utils.SendMessageAutoSplit(string.Format(Translator.GetString("AccuserGuide"), usesLeft), true, Title, Player.PlayerId);
        }, 5f, "Accuser.Guide");
    }

    public override bool CheckVoteAsVoter(PlayerControl votedFor)
    {
        if (!Player.IsAlive() || usesLeft <= 0) return true;

        if (selecting)
        {
            selecting = false;
            if (votedFor == null)
            {
                Utils.SendMessageAutoSplit(Translator.GetString("AccuserCanceled"), true, Title, Player.PlayerId);
                return false;
            }
            if (votedFor.PlayerId == Player.PlayerId) return true;

            usesLeft--;
            if (KillerIds.Contains(votedFor.PlayerId))
            {
                var role = votedFor.GetCustomRole();
                Logger.Info($"{Player.GetNameWithRole()} : {votedFor.GetNameWithRole()} はキルしていたため、成功した。", nameof(Accuser));
                Utils.SendMessageAutoSplit(
                    string.Format(Translator.GetString("AccuserSuccess"), votedFor.GetRealName(true), Utils.ColorString(Utils.GetRoleColor(role), Utils.GetRoleName(role))),
                    true, Title);
            }
            else
            {
                Logger.Info($"{Player.GetNameWithRole()} : {votedFor.GetNameWithRole()} はキルをしていなかったため、不発した。", nameof(Accuser));
                Utils.SendMessageAutoSplit(string.Format(Translator.GetString("AccuserFail"), votedFor.GetRealName(true)), true, Title, Player.PlayerId);
                if (OptionDieOnFail.GetBool())
                {
                    MeetingHudPatch.TryAddAfterMeetingDeathPlayers(CustomDeathReason.Suicide, Player.PlayerId);
                    Utils.SendMessageAutoSplit(Translator.GetString("AccuserDieOnFailNotice"), true, Title, Player.PlayerId);
                }
            }
            Utils.NotifyRoles(isForMeeting: true, NoCache: true);
            return false;
        }

        if (votedFor != null && votedFor.PlayerId == Player.PlayerId)
        {
            selecting = true;
            Utils.SendMessageAutoSplit(
                string.Format(Translator.GetString("AccuserSelect"), usesLeft),
                true, Title, Player.PlayerId);
            return false;
        }
        return true;
    }

    public override string GetProgressText(bool comms = false)
        => Utils.ColorString(RoleInfo.RoleColor, string.Format(Translator.GetString("AccuserProgress"), usesLeft));
}
