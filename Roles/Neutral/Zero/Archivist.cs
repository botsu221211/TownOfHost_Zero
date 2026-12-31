using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AmongUs.GameOptions;
using HarmonyLib;
using MS.Internal.Xml.XPath;
using TownOfHostZero.Attributes;
using TownOfHostZero.Modules;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Neutral
{
    public sealed class Archivist : RoleBase, IKiller, IMeetingTimeAlterable
    {
        public static readonly SimpleRoleInfo RoleInfo =
            SimpleRoleInfo.Create(
                typeof(Archivist),
                player => new Archivist(player),
                CustomRoles.Archivist,
                () => RoleTypes.Impostor,
                CustomRoleTypes.Neutral,
                (int)Options.offsetId.NeuY + 2800,
                SetupOptionItem,
                "アーキビスト",
                "#ffffff",
                true
            );
        public Archivist(PlayerControl player)
        : base(
            RoleInfo,
            player
        )
        {
            WinPriority = OptionWinPriority.GetInt();

            Cooldown = OptionCooldown.GetFloat();
            Cooldown = Math.Max(Cooldown, 0.001f);
            CanVent = OptionCanVent.GetBool();
            DecreaseMeetingTime = OptionDecreaseMeetingTime.GetInt();
            RevertOnDie_ = OptionRevertOnDie.GetBool();
            TargetNotify = OptionTargetNotify.GetBool();

            DecreasedTime = 0;
            Stealed.Clear();
            StealedOnTurn.Clear();
            NotifySteal.Clear();
            NotifyKaesu.Clear();
            Archivists.Add(this);
        }
        public override void OnDestroy()
        {
            DecreasedTime = 0;
            Stealed.Clear();
            StealedOnTurn.Clear();
            NotifySteal.Clear();
            NotifyKaesu.Clear();
            Archivists.Remove(this);
        }
        [GameModuleInitializer]
        public static void Init()
        {
            FirstNotify = OptionFirstNotify.GetBool();
        }
        private static OptionItem OptionWinPriority; static int WinPriority;
        private static OptionItem OptionCooldown; static float Cooldown;
        private static OptionItem OptionCanVent; static bool CanVent;
        private static OptionItem OptionDecreaseMeetingTime; static int DecreaseMeetingTime; //減る会議時間
        private static OptionItem OptionRevertOnDie; static bool RevertOnDie_; //死亡時に返却するか
        private static OptionItem OptionFirstNotify; static bool FirstNotify; //最初の会議で存在通知
        private static OptionItem OptionTargetNotify; static bool TargetNotify; //タゲに盗む/返すを通知
        public static HashSet<Archivist> Archivists = new();
        HashSet<byte> Stealed = new(); //盗んだプレイヤー
        HashSet<byte> StealedOnTurn = new(); //そのターンに盗んだプレイヤー
        HashSet<byte> NotifySteal = new(); //盗んだ通知が行くプレイヤー
        HashSet<byte> NotifyKaesu = new(); //返した通知が行くプレイヤー
        int DecreasedTime;
        enum OptionName
        {
            TimeThiefDecreaseMeetingTime,
            TimeThiefReturnStolenTimeUponDeath,
            ArchivistWinPriority,
            ArchivistFirstNotify,
            ArchivistTargetNotify,
        }

        private static void SetupOptionItem()
        {
            OptionWinPriority = IntegerOptionItem.Create(RoleInfo, 9, OptionName.ArchivistWinPriority, new(0, 50, 1), 0, false);
            OptionCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.Cooldown, new(0, 180, 0.5f), 30f, false)
                .SetValueFormat(OptionFormat.Seconds);
            OptionCanVent = BooleanOptionItem.Create(RoleInfo, 11, GeneralOption.CanVent, false, false);
            OptionDecreaseMeetingTime = IntegerOptionItem.Create(RoleInfo, 12, OptionName.TimeThiefDecreaseMeetingTime, new(1, 200, 1), 50, false)
                .SetValueFormat(OptionFormat.Seconds);
            OptionRevertOnDie = BooleanOptionItem.Create(RoleInfo, 13, OptionName.TimeThiefReturnStolenTimeUponDeath, true, false);
            OptionFirstNotify = BooleanOptionItem.Create(RoleInfo, 14, OptionName.ArchivistFirstNotify, true, false);
            OptionTargetNotify = BooleanOptionItem.Create(RoleInfo, 15, OptionName.ArchivistTargetNotify, true, false);
        }
        public override void ApplyGameOptions(IGameOptions opt)
        {
            opt.SetVision(false);
        }
        public bool CanKill { get; private set; } = false;
        public bool RevertOnDie => RevertOnDie_;
        public int CalculateMeetingTimeDelta() => DecreasedTime;
        public bool CanUseKillButton() => true;
        public float CalculateKillCooldown() => Cooldown;
        public bool CanUseSabotageButton() => false;
        public override bool OnInvokeSabotage(SystemTypes systemType) => false;
        public bool CanUseImpostorVentButton() => CanVent;
        public void OnCheckMurderAsKiller(MurderInfo info)
        {
            info.DoKill = false;
            var (killer, target) = info.AttemptTuple;

            if (Stealed.Contains(target.PlayerId))
            {
                Stealed.Remove(target.PlayerId);
                NotifyKaesu.Add(target.PlayerId);
                DecreasedTime -= DecreaseMeetingTime;
                Utils.NotifyRoles(ForceLoop: true, SpecifySeer: killer);
                killer.SetKillCooldown();
            }
            else if (!StealedOnTurn.Contains(target.PlayerId))
            {
                Stealed.Add(target.PlayerId);
                NotifySteal.Add(target.PlayerId);
                StealedOnTurn.Add(target.PlayerId);
                Utils.NotifyRoles(ForceLoop: true, SpecifySeer: killer);
                killer.SetKillCooldown();
            }
        }
        public override void OnStartMeeting()
        {
            NotifySteal.Do(p => Utils.SendMessageAutoSplit(GetString("ArchivistTargetNotifySteal"), true, sendTo: p));
            NotifyKaesu.Do(p => Utils.SendMessageAutoSplit(GetString("ArchivistTargetNotifyReturn"), true, sendTo: p));

            StealedOnTurn.Clear();
            NotifySteal.Clear();
            NotifyKaesu.Clear();
        }
#pragma warning disable IDE0305
        public static void OnReportDeadBody()
        {
            if (!CustomRoles.Archivist.IsPresent()) return;
            if (MeetingTimeManager.archivisttime <= 0)
            {
                var pcs = Main.AllPlayerControls.Where(p => p.Is(CustomRoles.Archivist));
                HashSet<byte> ids = new();
                pcs.Do(pc => ids.Add(pc.PlayerId));

                CustomWinnerHolder.SetPriorityWinner(CustomWinner.Archivist, WinPriority, ids.ToArray());
                return;
            }
            _ = new LateTask(() =>
            {
                if (FirstNotify && MeetingStates.FirstMeeting)
                {
                    Utils.SendMessageAutoSplit(GetString("ArchivistAliveNotify"), true);
                }
            } , 5f, "");
        }
#pragma warning restore IDE0305
        // 投票できない = どれかのアーキビストに票を盗まれている (アーキビストがいない試合では全員投票できる)
        public static bool DoVote(byte voter) => !Archivists.Any(arch => arch.Stealed.Contains(voter));
        public override string GetProgressText(bool comms = false)
        {
            return $"<{RoleInfo.RoleColorCode}>({(DecreasedTime == 0 ? "+-0" : DecreasedTime)}s)</color>";
        }
        public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
        {
            if (seen == null) return "";
            if (Stealed.Contains(seen.PlayerId)) return $"<{RoleInfo.RoleColorCode}>★</color>";
            return "";
        }
    }
}
