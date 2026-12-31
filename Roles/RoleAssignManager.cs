using System;
using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;

using TownOfHostZero.Roles.Core;
using static TownOfHostZero.Translator;

namespace TownOfHostZero.Roles
{
    public static class RoleAssignManager
    {
        private static readonly int idStart = (int)Options.offsetId.FeatSpecial + 200;
        class RandomAssignOptions
        {
            public int Min => min();
            private Func<int> min;
            public int Max => max();
            private Func<int> max;
            public OptionItem MinOption { get; private set; }
            public OptionItem MaxOption { get; private set; }

            private RandomAssignOptions(int id, OptionItem parent, CustomRoleTypes roleTypes, int maxCount)
            {
                var replacementDictionary = new Dictionary<string, string>()
                { { "%roleType%", GetString( $"CustomRoleTypes.{roleTypes}") } };

                var minOption = IntegerOptionItem.Create(idStart + id + 1, "RoleTypeMin", new(0, maxCount, 1), 0, TabGroup.ModMainSettings, false)
                    .SetParent(parent)
                    .SetValueFormat(OptionFormat.Players);
                var maxOption = IntegerOptionItem.Create(idStart + id + 2, "RoleTypeMax", new(0, maxCount, 1), 0, TabGroup.ModMainSettings, false)
                    .SetParent(parent)
                    .SetValueFormat(OptionFormat.Players);

                minOption.ReplacementDictionary =
                maxOption.ReplacementDictionary = replacementDictionary;

                MinOption = minOption;
                MaxOption = maxOption;
                min = () => minOption.GetInt();
                max = () => maxOption.GetInt();

                RandomAssignOptionsCollection.Add(roleTypes, this);
            }
            public static RandomAssignOptions Create(int id, OptionItem parent, CustomRoleTypes roleTypes, int maxCount = 15)
                => new(id, parent, roleTypes, maxCount);
        }
        private static AssignAlgorithm AssignMode => assignMode();
        private static Func<AssignAlgorithm> assignMode;
        private enum AssignAlgorithm
        {
            Fixed,
            Random
        }
        private static readonly string[] AssignModeSelections =
        {
            "AssignAlgorithm.Fixed",
            "AssignAlgorithm.Random"
        };
        private static readonly CustomRoles[] AllMainRoles = CustomRolesHelper.AllMainRoles;
        public static OptionItem OptionAssignMode;
        private static Dictionary<CustomRoleTypes, RandomAssignOptions> RandomAssignOptionsCollection = new(CustomRolesHelper.AllRoleTypes.Length);
        private static Dictionary<CustomRoleTypes, int> AssignCount = new(CustomRolesHelper.AllRoleTypes.Length);
        private static List<CustomRoles> AssignRoleList = new(CustomRolesHelper.AllRoles.Length);
        public static void SetupOptionItem()
        {
            OptionAssignMode = StringOptionItem.Create(idStart, "AssignMode", AssignModeSelections, 0, TabGroup.ModMainSettings, false)
                .SetColor(Palette.LightBlue);

            assignMode = () => (AssignAlgorithm)OptionAssignMode.GetInt();
            RandomAssignOptionsCollection.Clear();
            RandomAssignOptions.Create(10, OptionAssignMode, CustomRoleTypes.Impostor, 3);
            RandomAssignOptions.Create(20, OptionAssignMode, CustomRoleTypes.Madmate);
            RandomAssignOptions.Create(30, OptionAssignMode, CustomRoleTypes.Crewmate);
            RandomAssignOptions.Create(40, OptionAssignMode, CustomRoleTypes.Neutral);
            Modules.AssignByPlayerCount.SetupCustomOption((int)Options.offsetId.FeatSpecial + 1000, OptionAssignMode);
        }
        /// <summary>今、陣営ごとのアサイン数(ランダム)を使っているか</summary>
        public static bool IsRandomAssign => AssignMode == AssignAlgorithm.Random;
        /// <summary>陣営のアサイン数(最大)。ランダムでない時は null</summary>
        public static int? GetTypeMax(CustomRoleTypes type)
            => IsRandomAssign && RandomAssignOptionsCollection.TryGetValue(type, out var o) ? o.Max : null;
        public static int? GetTypeMin(CustomRoleTypes type)
            => IsRandomAssign && RandomAssignOptionsCollection.TryGetValue(type, out var o) ? o.Min : null;
        /// <summary>陣営のアサイン数(最小・最大)の値を変える(人数ごとのアサイン数から)</summary>
        public static void SetTypeMinMax(CustomRoleTypes type, int min, int max)
        {
            if (!RandomAssignOptionsCollection.TryGetValue(type, out var o)) return;
            // 整数の設定は 0 から 1 ずつなので、値と番号が同じ
            if (o.MinOption.CurrentValue != min) o.MinOption.SetValue(min);
            if (o.MaxOption.CurrentValue != max) o.MaxOption.SetValue(max);
        }
        public static bool CheckRoleCount()
        {
            if (AssignMode == AssignAlgorithm.Fixed) return true;
            var result = true;
            var opt = Main.NormalOptions.Cast<IGameOptions>();

            var playerCount = PlayingCount;
            var numImpostors = Math.Min(playerCount, opt.GetInt(Int32OptionNames.NumImpostors));

            var impOptions = RandomAssignOptionsCollection[CustomRoleTypes.Impostor];

            var min = impOptions.Min;
            var max = impOptions.Max;
            if (min > max || min > numImpostors || max > numImpostors)
            {
                var msg = GetString("Warning.NotMatchImpostorCount");
                Logger.SendInGame(msg);
                Logger.Warn(msg, "BeginGame");
                result = false;
            }
            var roleMinCount = 0;
            foreach (var options in RandomAssignOptionsCollection.Values)
                roleMinCount += options.Min;
            if (roleMinCount > playerCount)
            {
                var msg = GetString("Warning.NotMatchRoleCount");
                Logger.SendInGame(msg);
                Logger.Warn(msg, "BeginGame");
                result = false;
            }

            return result;
        }
        public static void SelectAssignRoles()
        {
            AssignCount.Clear();
            AssignRoleList.Clear();

            switch (AssignMode)
            {
                case AssignAlgorithm.Fixed:
                    SetFixedAssignRole();
                    SetAddOnsList(true);
                    break;
                case AssignAlgorithm.Random:
                    SetRandomAssignCount();
                    SetRandomAssignRoleList();
                    SetAddOnsList(false);
                    break;
            }

            RemoveRolesWithoutPartner();
            Modules.ForcedRoles.Apply(AssignRoleList, AssignCount); // TOH_Zero: 確定役職(/force)
            AssignRoleList.Sort();
            Logger.Info($"{string.Join(", ", AssignCount)}", "AssignCount");
            Logger.Info($"{string.Join(", ", AssignRoleList)}", "AssignRoleList");
        }
        /// <summary>
        /// 相方の役職がいないと意味がない役職(相方が出る時だけ出す)。キー: 役職、値: いないといけない相方
        /// 例: 背徳者は妖狐がいないと後追い自殺してしまう
        /// </summary>
        private static readonly Dictionary<CustomRoles, CustomRoles[]> RequiredPartners = new()
        {
            [CustomRoles.Immoralist] = new[] { CustomRoles.FoxSpirit },
            [CustomRoles.JClient] = new[] { CustomRoles.Jackal },
            [CustomRoles.Reindeer] = new[] { CustomRoles.Santa },
        };
        /// <summary>
        /// 相方が抽選に入っていない役職を外し、外した枠は同じ陣営のほかの役職で引き直す (TOH_Zero)。
        /// 引き直せる役職が無ければ、今まで通り普通のクルー・インポスターになる
        /// </summary>
        private static void RemoveRolesWithoutPartner()
        {
            // 引き直した役職がまた相方の要る役職になることもあるので、変わらなくなるまで繰り返す(念のため回数に上限)
            for (int round = 0; round < 5; round++)
            {
                var changed = false;
                foreach (var (role, partners) in RequiredPartners)
                {
                    if (!AssignRoleList.Contains(role)) continue;
                    if (partners.Any(p => AssignRoleList.Contains(p))) continue;
                    var removed = AssignRoleList.RemoveAll(r => r == role);
                    changed = true;
                    Logger.Info($"{role} は相方({string.Join(",", partners)})がいないので外しました ({removed}人)", "AssignRoleList");
                    for (int i = 0; i < removed; i++)
                    {
                        var replacement = DrawReplacement(role.GetAssignRoleType(), role);
                        if (replacement == null)
                        {
                            Logger.Info($"{role} の代わりに引ける役職が無いので、普通の役職になります", "AssignRoleList");
                            continue;
                        }
                        AssignRoleList.Add(replacement.Value);
                        Logger.Info($"{role} の代わりに {replacement} を引き直しました", "AssignRoleList");
                    }
                }
                // デプラバー: ラバーズが出ない試合では外して引き直す
                if (AssignRoleList.Contains(CustomRoles.DepriveLover) && !Neutral.DepriveLover.CanAssign(AssignRoleList))
                {
                    var removed = AssignRoleList.RemoveAll(r => r == CustomRoles.DepriveLover);
                    changed = true;
                    Logger.Info($"DepriveLover はラバーズが出ないので外しました ({removed}人)", "AssignRoleList");
                    for (int i = 0; i < removed; i++)
                    {
                        var replacement = DrawReplacement(CustomRoles.DepriveLover.GetAssignRoleType(), CustomRoles.DepriveLover);
                        if (replacement != null) AssignRoleList.Add(replacement.Value);
                        Logger.Info($"DepriveLover の代わり: {replacement?.ToString() ?? "普通の役職"}", "AssignRoleList");
                    }
                }
                if (!changed) break;
            }
        }

        /// <summary>
        /// 外した枠の代わりの役職を引く。同じ陣営(アサイン枠)で、出現率が 0% でなく、まだ最大人数まで出ていない 1 人用の役職から、
        /// 出現率の重みで選ぶ。相方の要る役職で相方がいないもの・外した役職そのものは選ばない
        /// </summary>
        private static CustomRoles? DrawReplacement(CustomRoleTypes type, CustomRoles removedRole)
        {
            var candidates = new List<(CustomRoles role, int weight)>();
            foreach (var role in AllMainRoles)
            {
                if (role == removedRole || !role.IsAssignable()) continue;
                if (!Options.IsCCMode && role.IsCCLeaderRoles()) continue;
                var chance = role.GetChance();
                if (chance <= 0) continue;
                var units = role.GetAssignUnitRolesArray();
                if (units.Length != 1 || units[0] != role) continue; // コンビ役などは枠の数が変わるので選ばない
                if (role.GetAssignRoleType() != type) continue;
                if (AssignRoleList.Count(r => r == role) >= role.GetAssignCount()) continue;
                if (RequiredPartners.TryGetValue(role, out var partners) && !partners.Any(p => AssignRoleList.Contains(p))) continue;
                if (role == CustomRoles.DepriveLover && !Neutral.DepriveLover.CanAssign(AssignRoleList)) continue;
                candidates.Add((role, chance));
            }
            if (candidates.Count == 0) return null;
            var total = candidates.Sum(c => c.weight);
            var r = IRandom.Instance.Next(total);
            foreach (var (role, weight) in candidates)
            {
                if (r < weight) return role;
                r -= weight;
            }
            return candidates[^1].role;
        }
        ///<summary>
        ///役職の固定アサイン抽選
        ///chance が 100% の役職は必ず追加、1〜99% の役職は設定確率で抽選
        ///</summary>
        /// <summary>役職を配る人数 (GM のホストは配らないので数えない)</summary>
        private static int PlayingCount => GameData.Instance.PlayerCount - (Options.EnableGM.GetBool() ? 1 : 0);
        private static void SetFixedAssignRole()
        {
            int numImpostorsLeft = Math.Min(PlayingCount, Main.RealOptionsData.GetInt(Int32OptionNames.NumImpostors));
            int numOthersLeft = PlayingCount - numImpostorsLeft;
            var rand = IRandom.Instance;

            foreach (var role in GetCandidateRoleList(0).OrderBy(x => Guid.NewGuid()))
            {
                if (numImpostorsLeft <= 0 && numOthersLeft <= 0) break;

               
                var chance = role.GetChance();
                if (chance < 100)
                {
                    var r = rand.Next(100);
                    if (r >= chance) continue;
                }

                var targetRoles = role.GetAssignUnitRolesArray();
                var numImpostorAssign = targetRoles.Count(role => role.GetAssignRoleType() == CustomRoleTypes.Impostor);
                var numOthersAssign = targetRoles.Length - numImpostorAssign;
                if (numImpostorAssign > numImpostorsLeft
                || numOthersAssign > numOthersLeft) continue;

                AssignRoleList.AddRange(targetRoles);
                numImpostorsLeft -= numImpostorAssign;
                numOthersLeft -= numOthersAssign;
            }

            foreach (var roleType in CustomRolesHelper.AllRoleTypes)
            {
                var count = AssignRoleList.Count(role => role.GetAssignRoleType() == roleType);
                AssignCount.Add(roleType, count);
            }
        }
        ///<summary>
        ///設定と実際の人数から各役職のアサイン数を決定
        ///</summary>
        private static void SetRandomAssignCount()
        {

            var rand = IRandom.Instance;
            int numImpostors = Math.Min(PlayingCount, Main.RealOptionsData.GetInt(Int32OptionNames.NumImpostors));
            //インポスター以外の人数
            //マッド、クルー、ニュートラル合計の限界値
            int numOthers = PlayingCount - numImpostors;

            List<CustomRoleTypes> otherRoleTypesList = new();
            if (numOthers > 0) //マッド、クルー、ニュートラルの人数決定
            {
                var otherRoleTypesOptions = RandomAssignOptionsCollection.Where(x => x.Key != CustomRoleTypes.Impostor);
                //一旦最少人数を設定
                foreach (var (roleType, options) in otherRoleTypesOptions)
                    otherRoleTypesList.AddRange(Enumerable.Repeat(roleType, options.Min).ToList());

                //超えている場合はランダムに削除
                while (otherRoleTypesList.Count > numOthers)
                    otherRoleTypesList.RemoveAt(rand.Next(otherRoleTypesList.Count));

                int numAdditional = numOthers - otherRoleTypesList.Count;
                if (numAdditional > 0) //最少人数で限界値に満たない場合
                {
                    List<CustomRoleTypes> additionalList = new();
                    foreach (var (roleType, options) in otherRoleTypesOptions)
                    {
                        //追加人数を取得
                        int additionalCount = Math.Max(0, rand.Next(options.Max - options.Min + 1));

                        additionalList.AddRange(Enumerable.Repeat(roleType, additionalCount).ToList());
                    }

                    //超えている場合はランダムに削除
                    while (additionalList.Count > numAdditional)
                        additionalList.RemoveAt(rand.Next(additionalList.Count));

                    otherRoleTypesList.AddRange(additionalList);
                }
            }

            //Dictionaryに変換
            foreach (var (roleTypes, options) in RandomAssignOptionsCollection)
            {
                if (roleTypes == CustomRoleTypes.Impostor)
                {
                    int impAssignCount = Math.Min(numImpostors, rand.Next(options.Min, options.Max + 1));
                    AssignCount.Add(roleTypes, impAssignCount);
                }
                else
                    AssignCount.Add(roleTypes, otherRoleTypesList.Count(x => x == roleTypes));
            }
        }
        ///<summary>
        ///役職のアサイン抽選
        ///既に決まったアサイン枠数に合わせて決定
        ///</summary>
        private static void SetRandomAssignRoleList()
        {
            List<(CustomRoles, int)> randomRoleTicketPool = new(); //ランダム抽選時のプール
            var rand = IRandom.Instance;
            var assignCount = new Dictionary<CustomRoleTypes, int>(AssignCount); //アサイン枠のDictionary
            foreach (var role in GetCandidateRoleList(100).OrderBy(x => Guid.NewGuid()))
            {
                var targetRoles = role.GetAssignUnitRolesArray();
                //アサイン枠が足りてない場合
                if (CustomRolesHelper.AllRoleTypes.Any(
                    type => assignCount.TryGetValue(type, out var count) &&
                    targetRoles.Count(role => role.GetAssignRoleType() == type) > count
                )) continue;

                foreach (var targetRole in targetRoles)
                {
                    AssignRoleList.Add(targetRole);
                    var targetRoleType = targetRole.GetAssignRoleType();
                    if (assignCount.ContainsKey(targetRoleType))
                        assignCount[targetRoleType]--;
                }
            }
            if (assignCount.All(kvp => kvp.Value <= 0)) return;

            foreach (var role in AllMainRoles.OrderBy(x => Guid.NewGuid())) //確定枠が偏らないようにシャッフル
            {
                if (!role.IsAssignable()) continue;

                var chance = role.GetChance();
                var count = role.GetAssignCount();
                if (chance is 0 or 100) continue;
                if (count == 0) continue;
                for (var i = 0; i < count; i++)
                {
                    if (chance < 100 && rand.Next(100) >= chance) continue;
                    randomRoleTicketPool.Add((role, i));
                }
            }

            //確定分では足りない場合に抽選を行う
            while (assignCount.Any(kvp => kvp.Value > 0) && randomRoleTicketPool.Count > 0)
            {
                var selectedTicket = randomRoleTicketPool[rand.Next(randomRoleTicketPool.Count)];
                Logger.Info($"{selectedTicket.Item1}", "SetRandomAssignRoleList");
                var targetRoles = selectedTicket.Item1.GetAssignUnitRolesArray();
                Logger.Info($"{targetRoles}", "SetRandomAssignRoleList");
                //アサイン枠が足りていれば追加
                if (CustomRolesHelper.AllRoleTypes.Where(type => type != CustomRoleTypes.Unit).All(type => targetRoles.Count(role => role.GetAssignRoleType() == type) <= assignCount[type]))
                {
                    foreach (var targetRole in targetRoles)
                    {
                        AssignRoleList.Add(targetRole);
                        assignCount[targetRole.GetAssignRoleType()]--;
                    }
                }
                //1-9個ある同じチケットを削除
                randomRoleTicketPool.RemoveAll(x => x == selectedTicket);
            }
        }
        ///<summary>
        ///属性のアサイン抽選
        ///枠制限が無いので個別に抽選
        ///</summary>
        private static void SetAddOnsList(bool isFixedAssign = false)
        {
            foreach (var subRole in CustomRolesHelper.AllAddOnRoles)
            {
                if (subRole.IsFirstWriteAddOn()) continue;

                var chance = subRole.GetChance();
                var count = subRole.GetAssignCount();
                if (chance == 0 || count == 0) continue;
                var rnd = IRandom.Instance;
                for (var i = 0; i < count; i++) 
                    if (rnd.Next(100) < chance)
                        AssignRoleList.AddRange(subRole.GetAssignUnitRolesArray());
            }
        }
        private static List<CustomRoles> GetCandidateRoleList(int availableRate)
        {
            var candidateRoleList = new List<CustomRoles>();
            foreach (var role in AllMainRoles)
            {
                if (!role.IsAssignable()) continue;
                if (!Options.IsCCMode && role.IsCCLeaderRoles()) continue;

                var chance = role.GetChance();
                var count = role.GetAssignCount();
                if (chance < availableRate || count == 0) continue;
                candidateRoleList.AddRange(Enumerable.Repeat(role, count).ToList());
            }
            return candidateRoleList;
        }
        public static RoleAssignInfo GetRoleAssignInfo(this CustomRoles role) =>
            CustomRoleManager.GetRoleInfo(role)?.AssignInfo;
        private static CustomRoleTypes GetAssignRoleType(this CustomRoles role) =>
            role.GetRoleAssignInfo()?.AssignRoleType ?? role.GetCustomRoleTypes();
        private static bool IsAssignable(this CustomRoles role)
            => role.GetRoleAssignInfo()?.IsInitiallyAssignable ?? true;
        /// <summary>
        /// アサインの抽選回数
        /// </summary>
        private static int GetAssignCount(this CustomRoles role)
        {
            int maximumCount = role.GetCount();
            int assignUnitCount = role.GetRoleAssignInfo()?.AssignUnitCount ??
                role switch
                {
                    CustomRoles.Lovers => 2,
                    _ => 1,
                };
            return maximumCount / assignUnitCount;
        }
        ///<summary>
        ///RoleOptionのKey => 実際にアサインされる役職の配列
        ///両陣営役職、コンビ役職向け
        ///</summary>
        private static CustomRoles[] GetAssignUnitRolesArray(this CustomRoles role)
            => role.GetRoleAssignInfo()?.AssignUnitRoles ??
            role switch
            {
                CustomRoles.Lovers => new CustomRoles[2] { CustomRoles.Lovers, CustomRoles.Lovers },
                _ => new CustomRoles[1] { role },
            };
        public static bool IsPresent(this CustomRoles role) => AssignRoleList.Any(x => x == role);
        public static int GetRealCount(this CustomRoles role) => AssignRoleList.Count(x => x == role);
        public static List<CustomRoles> GetAssignRoleList() => new(AssignRoleList);
    }
    public class RoleAssignInfo
    {
        public RoleAssignInfo(CustomRoles role, CustomRoleTypes roleType)
        {
            AssignRoleType = roleType;
            IsInitiallyAssignableCallBack = () => true;
            AssignCountRule =
                roleType == CustomRoleTypes.Impostor ? new(1, 3, 1) : new(1, 15, 1);
            AssignUnitRoles =
                Enumerable.Repeat(role, AssignCountRule.Step).ToArray();
        }
        /// <summary>
        /// どのアサイン枠を消費するか
        /// </summary>
        public CustomRoleTypes AssignRoleType { get; init; }
        /// <summary>
        /// 試合開始時にアサインされるかどうかのデリゲート
        /// </summary>
        public Func<bool> IsInitiallyAssignableCallBack { get; init; }
        public bool IsInitiallyAssignable => IsInitiallyAssignableCallBack.Invoke();
        /// <summary>
        /// 人数設定の最小人数, 最大人数, 一単位数
        /// </summary>
        public IntegerValueRule AssignCountRule { get; init; }
        /// <summary>
        /// 人数設定に対し何人単位でアサインするか
        /// 役職の抽選回数 = 設定人数 / AssignUnitCount
        /// </summary>
        public int AssignUnitCount => AssignCountRule.Step;
        /// <summary>
        /// 実際にアサインされる役職の内訳
        /// </summary>
        public CustomRoles[] AssignUnitRoles { get; init; }
    }
}