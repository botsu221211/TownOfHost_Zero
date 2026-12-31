using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;

using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Neutral
{
    public sealed class GingerMan : RoleBase, IKiller, IAdditionalWinner
    {
        public static readonly SimpleRoleInfo RoleInfo =
            SimpleRoleInfo.Create(
                typeof(GingerMan),
                player => new GingerMan(player),
                CustomRoles.GingerMan,
                () => RoleTypes.Impostor,
                CustomRoleTypes.Neutral,
                (int)Options.offsetId.NeuY + 2500,
                SetupOptionItem,
                "ジンジャーマン",
                "#f4a460",
                true,
                introSound: () => GetIntroSound(RoleTypes.Crewmate)
            );
        public GingerMan(PlayerControl player)
        : base(
            RoleInfo,
            player,
            () => HasTask.False
        )
        {
            WinPriority = OptionWinPriority.GetInt();
            KillCooldown = OptionKillCooldown.GetFloat();
            CanVent = OptionCanVent.GetBool();
            Meeting = OptionNeedMeeting.GetBool();
            DieCanWin = OptionDieCanWin.GetBool();

            WinCount = OptionWinCount.GetInt();
            FirstWinConut = OptionWinCount.GetInt();
            AddWinCount = OptionAddWinCount.GetInt();
            FirstAddWinCount = OptionAddWinCount.GetInt();
            if (AddWinCount is 0) AddWinCount = 999;
            Count = 0;
            WinWait = false;
            Wined = false;
            PublicedPlayers.Clear();
        }
        private static OptionItem OptionWinPriority; static int WinPriority; //勝利優先度
        private static OptionItem OptionKillCooldown; static float KillCooldown; //公開クール
        private static OptionItem OptionCanVent; static bool CanVent; //ベントを使える
        private static OptionItem OptionWinCount; int WinCount; static int FirstWinConut;//単独勝利の公開人数
        private static OptionItem OptionAddWinCount; int AddWinCount; static int FirstAddWinCount;//追加勝利の公開人数
        private static OptionItem OptionDieCanWin; static bool DieCanWin; //死んでても勝てるか
        private static OptionItem OptionNeedMeeting; static bool Meeting; //会議挟まないと勝てない
        List<byte> PublicedPlayers = new(); //役公開した人
        bool WinWait; //勝利待ちか
        int Count; //名乗った回数
        bool Wined; //単独勝利してるか　重複勝利防止用
        private static void SetupOptionItem()
        {
            OptionWinPriority = IntegerOptionItem.Create(RoleInfo, 9, "FirstVictimWinPriority", new(0, 100, 1), 50, false);
            OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 20f, false)
                .SetValueFormat(OptionFormat.Seconds);
            OptionCanVent = BooleanOptionItem.Create(RoleInfo, 11, GeneralOption.CanVent, false, false);
            OptionWinCount = IntegerOptionItem.Create(RoleInfo, 12, "GingerManWinCount", new(0, 14, 1), 3, false)
                .SetValueFormat(OptionFormat.Players);
            OptionAddWinCount = IntegerOptionItem.Create(RoleInfo, 13, "GingerManAddWinCount", new(0, 14, 1), 2, false)
                .SetValueFormat(OptionFormat.Players);
            OptionDieCanWin = BooleanOptionItem.Create(RoleInfo, 14, GeneralOption.DieCanWin, false, false, OptionAddWinCount)
                .SetEnabled(() => OptionAddWinCount.GetInt() > 0);
            OptionNeedMeeting = BooleanOptionItem.Create(RoleInfo, 15, "GingerManMeeting", false, false);
        }
        public bool CheckWin(ref CustomRoles winnerRole) => (AddWinCount <= 0 || WinWait) && !Wined && (DieCanWin || Player.IsAlive());
        public bool IsKiller => false;
        public float CalculateKillCooldown() => KillCooldown;
        public bool CanUseImpostorVentButton() => CanVent;
        public static bool CheckExile(byte exiled)
        {
            var pc = Utils.GetPlayerById(exiled);
            //切断時の特例処理。多分trueでもいい
            if (pc is null)
            {
                var state = PlayerState.GetByPlayerId(exiled);
                return state?.GetNowMainRole() != CustomRoles.GingerMan;
            }
            if (pc.Is(CustomRoles.GingerMan)) return false;
            return true;
        }
        /// <summary>
        /// 1人だけに付けても壊れない属性。ラバーズ・宿敵(相手が要る)、ラストインポスター(インポスター専用)、
        /// ワークホース(タスクが増える)、チェインシフター(役職と組)は付けない
        /// </summary>
        static readonly CustomRoles[] GivableAddons =
        {
            CustomRoles.AddWatch, CustomRoles.AddLight, CustomRoles.AddSeer, CustomRoles.Autopsy, CustomRoles.Revenger,
            CustomRoles.Management, CustomRoles.Sending, CustomRoles.TieBreaker, CustomRoles.Loyalty, CustomRoles.PlusVote,
            CustomRoles.Guarding, CustomRoles.AddBait, CustomRoles.Refusing, CustomRoles.Revealer, CustomRoles.Sunglasses,
            CustomRoles.Clumsy, CustomRoles.InfoPoor, CustomRoles.NonReport,
        };
        /// <summary>付ける属性を選ぶ(付けられる物が無ければ NotAssigned)</summary>
        static CustomRoles SelectRandomAddon(PlayerControl target)
        {
            bool isMadmate = target.Is(CustomRoleTypes.Madmate);
            var owned = target.GetCustomSubRoles();
            var candidates = GivableAddons
                .Where(addon => (isMadmate || addon != CustomRoles.Loyalty) && !owned.Contains(addon))
                .ToArray();
            if (candidates.Length == 0) return CustomRoles.NotAssigned;
            return candidates[IRandom.Instance.Next(candidates.Length)];
        }

        public override void OnMurderPlayerAsTarget(MurderInfo info)
        {
            var killer = info.AttemptKiller;
            if (killer is null) return;
            //シャッフル
            var addon = SelectRandomAddon(killer);
            if (addon == CustomRoles.NotAssigned) return;

            killer.RpcSetCustomRole(addon);
        }
        public void OnCheckMurderAsKiller(MurderInfo info)
        {
            info.DoKill = false;
            var target = info.AttemptTarget;
            if (PublicedPlayers.Contains(target.PlayerId)) return;

            if (WinCount > 0) WinCount--;
            if (AddWinCount > 0) AddWinCount--;
            Count++;
            SendRPC_SyncCount();
            PublicedPlayers.Add(target.PlayerId);
            Utils.NotifyRoles(SpecifySeer: Player);
            Player.SetKillCooldown();
            if (WinCount <= 0)
            {
                RPC.PlaySoundRPC(Player.PlayerId, Sounds.TaskComplete);
                if (Meeting)
                {
                    WinWait = true;
                    SendRPC_WinWait();
                }
                else if (CustomWinnerHolder.WinnerTeam == CustomWinner.Default || CustomWinnerHolder.WinPriority < WinPriority)
                {
                    Win();
                }
            }
            else if (AddWinCount <= 0)
            {
                RPC.PlaySoundRPC(Player.PlayerId, Sounds.TaskComplete);
            }
        }
        public override void AfterMeetingTasks()
        {
            if (WinWait)
            {
                Win();
            }
        }
        void Win()
        {
            if (Wined) return;
            if (CustomWinnerHolder.SetPriorityWinner(CustomWinner.GingerMan, WinPriority, new[] { Player.PlayerId }))
            {
                Wined = true;
                CustomWinnerHolder.NeutralWinnerIds.Add(Player.PlayerId);
            }
        }
        void SendRPC_SyncCount()
        {
            using var sender = CreateSender(CustomRPC.GingerManSyncCount);
            sender.Writer.Write(WinCount);
            sender.Writer.Write(AddWinCount);
            sender.Writer.Write(Count);
        }
        void SendRPC_WinWait()
        {
            using var sender = CreateSender(CustomRPC.GingerManSyncWait);
            sender.Writer.Write(WinWait);
        }
        public override void ReceiveRPC(MessageReader reader, CustomRPC rpcType)
        {
            switch (rpcType)
            {
                case CustomRPC.GingerManSyncCount:
                    WinCount = reader.ReadInt32();
                    AddWinCount = reader.ReadInt32();
                    Count = reader.ReadInt32();
                    break;
                case CustomRPC.GingerManSyncWait:
                    WinWait = reader.ReadBoolean();
                    //if (WinWait && Player.AmOwner) RPC.PlaySound(PlayerControl.LocalPlayer.PlayerId, Sounds.TaskComplete);
                    break;
            }
        }
        public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
        {
            seen ??= seer;
            return PublicedPlayers.Contains(seen.PlayerId) ? $"<{RoleInfo.RoleColorCode}>★</color>" : "";
        }
        public override string GetProgressText(bool comms = false)
        {
            if (AddWinCount != 999)
            {
                return $"<{RoleInfo.RoleColorCode}>({Count}/{FirstAddWinCount}/{FirstWinConut})</color>";
            }
            return $"<{RoleInfo.RoleColorCode}>({Count}/{FirstWinConut})</color>";
        }
        public override void OverrideDisplayRoleNameAsSeen(PlayerControl seer, bool isMeeting, ref bool enabled, ref string roleText)
        {
            if (Is(seer)) return;
            if (seer != null && !seer.IsAlive())
            {
                enabled = true;
                return;
            }
            enabled = PublicedPlayers.Contains(seer?.PlayerId ?? 255);
        }
    }
}
