using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using UnityEngine;

using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;

namespace TownOfHostZero.Roles.Neutral;

/// <summary>
/// アンコンシャス / Unconscious (TOH_Zero)
/// ・毎ターン、行かないといけない部屋がランダムに決まる。その部屋に設定秒数いないまま会議になると失敗。設定回数失敗すると自殺
/// ・誰かの近くにいると、その人との信頼が貯まる(名前の横にゲージで出る・何人でも)。信頼が満タンの人が勝つと共存勝利
/// ・自分に投票した人との信頼は減る
/// ・キルはできない(能力のボタンも無い)
/// </summary>
public sealed class Unconscious : RoleBase, IAdditionalWinner
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Unconscious),
            player => new Unconscious(player),
            CustomRoles.Unconscious,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Neutral,
            (int)Options.offsetId.NeuY + 2300,
            SetupOptionItem,
            "アンコンシャス",
            "#8e7cc3"
        );
    public Unconscious(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.False
    )
    {
        trust = new();
        shownLevel = new();
        fails = 0;
        targetRoom = null;
    }

    private static OptionItem OptionStaySeconds;
    private static OptionItem OptionFailsToDie;
    private static OptionItem OptionTrustSeconds;
    private static OptionItem OptionVotePenalty;
    enum OptionName
    {
        UnconsciousStaySeconds,
        UnconsciousFailsToDie,
        UnconsciousTrustSeconds,
        UnconsciousVotePenalty,
    }

    private static void SetupOptionItem()
    {
        OptionStaySeconds = FloatOptionItem.Create(RoleInfo, 12, OptionName.UnconsciousStaySeconds, new(0f, 50f, 1f), 5f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionFailsToDie = IntegerOptionItem.Create(RoleInfo, 13, OptionName.UnconsciousFailsToDie, new(0, 10, 1), 3, false)
            .SetValueFormat(OptionFormat.Times);
        OptionTrustSeconds = FloatOptionItem.Create(RoleInfo, 14, OptionName.UnconsciousTrustSeconds, new(5f, 120f, 5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionVotePenalty = IntegerOptionItem.Create(RoleInfo, 15, OptionName.UnconsciousVotePenalty, new(0, 100, 5), 50, false)
            .SetValueFormat(OptionFormat.Percent);
    }

    private static readonly string Title = Utils.ColorString(RoleInfo.RoleColor, "【アンコンシャス】");
    /// <summary>信頼が貯まる距離</summary>
    private const float TrustRange = 1.5f;

    /// <summary>プレイヤー → 信頼(0〜100)</summary>
    private Dictionary<byte, float> trust;
    /// <summary>名前の横に出しているゲージの段階(変わった時だけ名前を送り直す)</summary>
    private Dictionary<byte, int> shownLevel;
    private int fails;
    private SystemTypes? targetRoom;
    private float stayTime;
    private bool roomDone;
    private int lastShownStay = -1;

    private int MaxFails => OptionFailsToDie.GetInt();

    public override void Add()
    {
        if (AmongUsClient.Instance.AmHost) ChooseRoom();
    }

    // ───── 部屋 ─────
    private void ChooseRoom()
    {
        roomDone = false;
        stayTime = 0f;
        lastShownStay = -1;
        var rooms = ShipStatus.Instance?.AllRooms?.ToArray()
            // 通路と外(マップの外側の広い場所)は除く。部屋の一覧は今のマップのもの
            .Where(r => r != null && r.roomArea != null && r.RoomId is not (SystemTypes.Hallway or SystemTypes.Outside))
            .Select(r => r.RoomId).Distinct().ToArray();
        if (rooms == null || rooms.Length == 0) { targetRoom = null; return; }
        targetRoom = rooms[IRandom.Instance.Next(rooms.Length)];
        Logger.Info($"{Player.GetNameWithRole()} : 行き先 = {targetRoom}", nameof(Unconscious));
    }

    /// <summary>部屋の名前(本編の翻訳を使う。全部のマップの部屋に名前がある)</summary>
    private static string RoomName(SystemTypes room)
    {
        try
        {
            var name = DestroyableSingleton<TranslationController>.Instance.GetString(room);
            if (!string.IsNullOrEmpty(name)) return name;
        }
        catch (System.Exception swallowedEx) { Logger.Swallowed(swallowedEx); }
        return Translator.GetString(room.ToString());
    }

    // ───── 毎フレーム: 部屋・信頼 ─────
    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return;
        if (!GameStates.IsInTask || MeetingHud.Instance != null || ExileController.Instance != null || !Main.introDestroyed) return;
        var dt = Time.fixedDeltaTime;
        var notify = false;

        // 部屋にいた時間
        if (targetRoom != null && !roomDone && Player.GetPlainShipRoom()?.RoomId == targetRoom)
        {
            stayTime += dt;
            var need = OptionStaySeconds.GetFloat();
            if (stayTime >= need)
            {
                roomDone = true;
                notify = true;
                Logger.Info($"{Player.GetNameWithRole()} : {targetRoom} に居られた", nameof(Unconscious));
            }
            else
            {
                var shown = Mathf.CeilToInt(need - stayTime);
                if (shown != lastShownStay) { lastShownStay = shown; notify = true; }
            }
        }

        // 近くの人との信頼
        var gain = dt / Mathf.Max(OptionTrustSeconds.GetFloat(), 0.1f) * 100f;
        var pos = Player.GetTruePosition();
        foreach (var pc in Main.AllAlivePlayerControls)
        {
            if (pc.PlayerId == Player.PlayerId) continue;
            if (Vector2.Distance(pos, pc.GetTruePosition()) > TrustRange) continue;
            trust.TryGetValue(pc.PlayerId, out var t);
            if (t >= 100f) continue;
            t = Mathf.Min(100f, t + gain);
            trust[pc.PlayerId] = t;
            if (Level(t) != (shownLevel.TryGetValue(pc.PlayerId, out var l) ? l : 0)) notify = true;
        }

        if (notify) Utils.NotifyRoles(SpecifySeer: Player);
    }

    // ───── 会議 ─────
    public override void OnStartMeeting()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || targetRoom == null) return;
        if (roomDone) return;
        fails++;
        Logger.Info($"{Player.GetNameWithRole()} : {targetRoom} に行けなかった ({fails}/{MaxFails})", nameof(Unconscious));
        var room = RoomName(targetRoom.Value);
        if (MaxFails > 0 && fails >= MaxFails)
        {
            Logger.Info($"{Player.GetNameWithRole()} : 失敗が{MaxFails}回になったので自殺", nameof(Unconscious));
            MeetingHudPatch.TryAddAfterMeetingDeathPlayers(CustomDeathReason.Suicide, Player.PlayerId);
            _ = new LateTask(() => Utils.SendMessageAutoSplit($"{room}に行けなかった…\n失敗が{MaxFails}回になったので、会議の後に自殺します。", true, Title, Player.PlayerId), 4f, "Unconscious.Fail");
        }
        else
        {
            var left = MaxFails > 0 ? $"(あと{MaxFails - fails}回失敗すると自殺)" : "";
            _ = new LateTask(() => Utils.SendMessageAutoSplit($"{room}に行けなかった…{left}", true, Title, Player.PlayerId), 4f, "Unconscious.Fail");
        }
    }

    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return;
        ChooseRoom();
        Utils.NotifyRoles(SpecifySeer: Player);
    }

    /// <summary>投票された時に呼ぶ(CastVotePatch)。自分に投票した人との信頼が減る</summary>
    public static void OnVote(byte voterId, byte targetId)
    {
        foreach (var u in CustomRoleManager.AllActiveRoles.Values.OfType<Unconscious>())
        {
            if (u.Player == null || u.Player.PlayerId != targetId || voterId == targetId) continue;
            u.trust.TryGetValue(voterId, out var t);
            var newT = Mathf.Max(0f, t - OptionVotePenalty.GetInt());
            u.trust[voterId] = newT;
            Logger.Info($"{u.Player.GetNameWithRole()} : {voterId} に投票されたので信頼 {t:0} → {newT:0}", nameof(Unconscious));
        }
    }

    // ───── 表示 ─────
    private static readonly string[] Gauge = { "▁", "▂", "▃", "▄", "▅", "▆", "▇", "█" };
    /// <summary>信頼の段階(0〜7、満タンは 8)</summary>
    private static int Level(float t) => t >= 100f ? 8 : Mathf.Clamp((int)(t / 12.5f), 0, 7);

    /// <summary>名前の横に信頼のゲージを出す(アンコンシャス本人の画面だけ)</summary>
    public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (seer != Player || seen == Player || !seen.IsAlive()) return "";
        trust.TryGetValue(seen.PlayerId, out var t);
        var level = Level(t);
        shownLevel[seen.PlayerId] = level;
        return level >= 8
            ? Utils.ColorString(new Color32(255, 215, 0, 255), "█")
            : Utils.ColorString(RoleInfo.RoleColor, Gauge[level]);
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer != Player || seen != Player || isForMeeting || !Player.IsAlive() || targetRoom == null) return "";
        var room = RoomName(targetRoom.Value);
        if (roomDone) return Utils.ColorString(RoleInfo.RoleColor, $"{room}に行けた");
        var need = OptionStaySeconds.GetFloat();
        var left = Mathf.Max(0, Mathf.CeilToInt(need - stayTime));
        return Utils.ColorString(RoleInfo.RoleColor, $"行き先: {room} (あと{left}秒いる)");
    }

    public override string GetProgressText(bool comms = false)
    {
        var full = trust.Count(kv => kv.Value >= 100f);
        var failText = MaxFails > 0 ? $" 失敗{fails}/{MaxFails}" : "";
        return Utils.ColorString(RoleInfo.RoleColor, $"(信頼{full}人{failText})");
    }

    // ───── 勝利: 信頼が満タンの人が勝ったら共存勝利 ─────
    public bool CheckWin(ref CustomRoles winnerRole)
    {
        if (!Player.IsAlive()) return false;
        foreach (var (id, t) in trust)
        {
            if (t < 100f) continue;
            var pc = Utils.GetPlayerById(id);
            if (pc != null && WillWin(pc)) return true;
        }
        return false;
    }

    /// <summary>
    /// その人が勝者になるか。トナカイ側(覚醒したトナカイとプレゼントしたサンタ)は、勝者に入るのがこの判定より後なので、
    /// トナカイの勝利かどうかで決める(ほかの勝利ではサンタは勝てない)
    /// </summary>
    private static bool WillWin(PlayerControl pc)
    {
        if (CustomWinnerHolder.CantWinPlayerIds.Contains(pc.PlayerId)) return false;
        if (pc.Is(CountTypes.Reindeer)) return CustomWinnerHolder.WinnerTeam == CustomWinner.Reindeer;
        return CustomWinnerHolder.WinnerIds.Contains(pc.PlayerId) || CustomWinnerHolder.WinnerRoles.Contains(pc.GetCustomRole());
    }
}
