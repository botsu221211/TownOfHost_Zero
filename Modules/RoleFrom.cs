using System.Collections.Generic;

using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// 役職の説明の最後に出す「From 〇〇」(TOH_Zero)。
/// ・移植した役職は、直接もってきた MOD の名前 (その MOD がさらに別の MOD からもってきた物でも、もってきた先の名前)
/// ・ここに書いていない役職は Zero で作ったもの (TownOfHost Zero)
/// ほかの MOD から移植したら Ported に足す。見た目だけで、試合には影響しない
/// </summary>
public static class RoleFrom
{
    private const string AmongUs = "Among Us", TOH = "TownOfHost", TOHY = "TownOfHost Y", Zero = "TownOfHost Zero";
    private const string TOHK = "TownOfHost K", TOHL = "TownOfHost L";
    private const string SNR = "SuperNewRoles", ExR = "ExtremeRoles", NoS = "Nebula on the Ship";

    /// <summary>Zero でほかの MOD から移植した役職・ほかの MOD と合同の役職</summary>
    private static readonly Dictionary<CustomRoles, string> Ported = new()
    {
        [CustomRoles.WaveCannon] = SNR,
        [CustomRoles.WaveCannonJackal] = SNR,
        [CustomRoles.RocketLauncher] = SNR,
        [CustomRoles.Santa] = SNR,
        [CustomRoles.Stefinder] = SNR,
        [CustomRoles.Smasher] = ExR,
        [CustomRoles.Bomber] = ExR,
        [CustomRoles.Neet] = ExR,
        [CustomRoles.Scarlet] = NoS,
        [CustomRoles.Ballooner] = TOHK,
        [CustomRoles.Insurer] = $"{TOHL}×{Zero}",
        [CustomRoles.KillMe] = TOHL,
        [CustomRoles.HateKiller] = TOHL,
        [CustomRoles.Thanatophobia] = $"{Zero}×{TOHL}",
    };

    private static readonly HashSet<CustomRoles> FromAmongUs = new()
    {
        CustomRoles.Crewmate, CustomRoles.Engineer, CustomRoles.Scientist, CustomRoles.Tracker, CustomRoles.Noisemaker,
        CustomRoles.Detective, CustomRoles.Judge, CustomRoles.GuardianAngel,
        CustomRoles.Impostor, CustomRoles.Shapeshifter, CustomRoles.Phantom, CustomRoles.Viper,
        CustomRoles.NormalEngineer, CustomRoles.NormalScientist, CustomRoles.NormalTracker, CustomRoles.NormalNoisemaker,
        CustomRoles.NormalDetective, CustomRoles.NormalJudge,
        CustomRoles.NormalImpostor, CustomRoles.NormalShapeshifter, CustomRoles.NormalPhantom, CustomRoles.NormalViper,
    };

    private static readonly HashSet<CustomRoles> FromTOH = new()
    {
        // インポスター
        CustomRoles.EvilWatcher, CustomRoles.BountyHunter, CustomRoles.FireWorks, CustomRoles.Mafia, CustomRoles.SerialKiller,
        CustomRoles.ShapeMaster, CustomRoles.Sniper, CustomRoles.Vampire, CustomRoles.Witch, CustomRoles.Warlock, CustomRoles.Mare,
        CustomRoles.Penguin, CustomRoles.Puppeteer, CustomRoles.TimeThief, CustomRoles.EvilTracker, CustomRoles.Stealth,
        CustomRoles.NekoKabocha, CustomRoles.Insider,
        // マッドメイト
        CustomRoles.Madmate, CustomRoles.MadGuardian, CustomRoles.MadSnitch, CustomRoles.SKMadmate,
        // クルー
        CustomRoles.NiceWatcher, CustomRoles.Bait, CustomRoles.Lighter, CustomRoles.Mayor, CustomRoles.SabotageMaster,
        CustomRoles.Sheriff, CustomRoles.Snitch, CustomRoles.SpeedBooster, CustomRoles.Trapper, CustomRoles.Dictator,
        CustomRoles.Doctor, CustomRoles.Seer, CustomRoles.TimeManager,
        // 第三陣営
        CustomRoles.Arsonist, CustomRoles.Egoist, CustomRoles.Jester, CustomRoles.Opportunist, CustomRoles.SchrodingerCat,
        CustomRoles.SchrodingerCatKiller, CustomRoles.Terrorist, CustomRoles.Executioner, CustomRoles.Jackal,
        // 属性・そのほか
        CustomRoles.LastImpostor, CustomRoles.Lovers, CustomRoles.Workhorse, CustomRoles.GM,
        CustomRoles.HASFox, CustomRoles.HASTroll,
    };

    private static readonly HashSet<CustomRoles> FromTOHY = new()
    {
        // インポスター
        CustomRoles.CustomImpostor, CustomRoles.Greedier, CustomRoles.Telepathisters, CustomRoles.BestieWolf, CustomRoles.EvilGuesser,
        CustomRoles.SelfBomber, CustomRoles.Charger, CustomRoles.CharismaStar, CustomRoles.Telekinetic, CustomRoles.Administer,
        CustomRoles.Godfather, CustomRoles.Janitor, CustomRoles.GodfatherAndJanitor,
        // マッドメイト
        CustomRoles.MadDictator, CustomRoles.MadBrackOuter, CustomRoles.MadNimrod, CustomRoles.MadScientist,
        CustomRoles.MadGuesser, CustomRoles.MadConnecter,
        // クルー
        CustomRoles.CustomCrewmate, CustomRoles.Bakery, CustomRoles.TaskManager, CustomRoles.SillySheriff, CustomRoles.GrudgeSheriff,
        CustomRoles.Nekomata, CustomRoles.Chairman, CustomRoles.Express, CustomRoles.Sympathizer, CustomRoles.Medic,
        CustomRoles.CandleLighter, CustomRoles.FortuneTeller, CustomRoles.Psychic, CustomRoles.Nimrod, CustomRoles.Detector,
        CustomRoles.Rabbit, CustomRoles.VentManager, CustomRoles.NiceGuesser,
        // 第三陣営
        CustomRoles.JSidekick, CustomRoles.JClient, CustomRoles.Workaholic, CustomRoles.DarkHide, CustomRoles.LoveCutter,
        CustomRoles.PlatonicLover, CustomRoles.Totocalcio, CustomRoles.Duelist, CustomRoles.God, CustomRoles.FoxSpirit,
        CustomRoles.Immoralist, CustomRoles.Ogre, CustomRoles.Pirate, CustomRoles.Gang, CustomRoles.ChainShifter,
        // 属性
        CustomRoles.AddWatch, CustomRoles.AddLight, CustomRoles.AddSeer, CustomRoles.Autopsy, CustomRoles.Revenger,
        CustomRoles.Management, CustomRoles.Sending, CustomRoles.TieBreaker, CustomRoles.Loyalty, CustomRoles.PlusVote,
        CustomRoles.Guarding, CustomRoles.AddBait, CustomRoles.Refusing, CustomRoles.Revealer, CustomRoles.Sunglasses,
        CustomRoles.Clumsy, CustomRoles.InfoPoor, CustomRoles.NonReport, CustomRoles.Archenemy, CustomRoles.ChainShifterAddon,
        // 猫取合戦
        CustomRoles.CCRedLeader, CustomRoles.CCBlueLeader, CustomRoles.CCYellowLeader, CustomRoles.CCNoCat,
        CustomRoles.CCRedCat, CustomRoles.CCBlueCat, CustomRoles.CCYellowCat,
    };

    public static string Get(CustomRoles role)
        => Ported.TryGetValue(role, out var name) ? name
            : FromAmongUs.Contains(role) ? AmongUs
            : FromTOH.Contains(role) ? TOH
            : FromTOHY.Contains(role) ? TOHY
            : Zero;

    /// <summary>説明文の最後に「From 〇〇」の行を足す</summary>
    public static string Append(string infoLong, CustomRoles role) => $"{infoLong?.TrimEnd()}\nFrom {Get(role)}";
}
