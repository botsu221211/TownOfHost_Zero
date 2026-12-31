using System.Collections.Generic;
using System.Linq;

namespace TownOfHostZero.Modules;

/// <summary>
/// 準備OK (/ready) (TOH_Zero)
/// ・ロビーで /ready と打つと、名前の前にチェックマークが付く(もう一度打つと外れる)
/// ・ホストも含めて全員が準備OKになったら、自動で開始する(5 秒のカウントダウン。誰かが外したり抜けたりしたら止める)
/// ・名前は本人の画面ごとに見せているだけなので、プレイヤーのデータの名前は変えない。開始する時に元の名前に戻す
/// </summary>
public static class ReadyCheck
{
    private static readonly HashSet<byte> ready = new();
    /// <summary>準備OKで始めたカウントダウンか(自分で始めたものだけ止める)</summary>
    private static bool startedByReady;
    private const string Mark = "<color=#5cff5c>✓</color> ";
    private static readonly string Title = "<color=#5cff5c>【準備OK】</color>";

    public static bool IsReady(byte playerId) => ready.Contains(playerId);

    // まだの人のお知らせ (TOH_Zero・MOD の設定「システム設定」)
    private static OptionItem RemindEnabled, RemindPercent, RemindInterval;
    private static float lastRemind;

    public static void SetupCustomOption(int id)
    {
        RemindEnabled = BooleanOptionItem.Create(id, "ReadyRemind", true, TabGroup.ModMainSettings, true)
            .SetGameMode(CustomGameMode.All);
        RemindPercent = IntegerOptionItem.Create(id + 1, "ReadyRemindPercent", new(10, 100, 10), 50, TabGroup.ModMainSettings, true)
            .SetParent(RemindEnabled).SetValueFormat(OptionFormat.Percent).SetGameMode(CustomGameMode.All);
        RemindInterval = IntegerOptionItem.Create(id + 2, "ReadyRemindInterval", new(10, 120, 5), 30, TabGroup.ModMainSettings, true)
            .SetParent(RemindEnabled).SetValueFormat(OptionFormat.Seconds).SetGameMode(CustomGameMode.All);
    }

    /// <summary>ロビーで毎フレーム呼ぶ。決めた割合の人が準備OKなら、決めた秒ごとに「あと誰か」を全員に出す</summary>
    public static void Tick()
    {
        if (!AmongUsClient.Instance.AmHost || RemindEnabled == null || !RemindEnabled.GetBool()) return;
        if (!GameStates.IsLobby || GameStates.IsCountDown || ready.Count == 0) return;
        var now = UnityEngine.Time.realtimeSinceStartup;
        if (now - lastRemind < RemindInterval.GetInt()) return;
        lastRemind = now;
        var players = Players.ToArray();
        var notReady = players.Where(pc => !ready.Contains(pc.PlayerId)).ToArray();
        if (notReady.Length == 0 || players.Length - notReady.Length < players.Length * RemindPercent.GetInt() / 100f) return;
        var names = string.Join("・", notReady.Select(pc => pc.Data.PlayerName));
        Utils.SendMessageAutoSplit($"準備OK {players.Length - notReady.Length}/{players.Length}人。あと {notReady.Length}人: {names}\n準備ができたら <color=yellow>/ready</color>", true, Title);
        Logger.Info($"まだの人のお知らせ: {names}", nameof(ReadyCheck));
    }

    /// <summary>名前に準備OKのマークを付ける(ロビーのホストの画面用)</summary>
    public static string Decorate(byte playerId, string name)
        => GameStates.IsLobby && ready.Contains(playerId) ? Mark + name : name;

    private static IEnumerable<PlayerControl> Players
        => Main.AllPlayerControls.Where(pc => pc != null && pc.Data != null && !pc.Data.Disconnected);

    /// <summary>/ready: 準備OK を付けたり外したりする</summary>
    public static void Toggle(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        if (!GameStates.IsLobby)
        {
            Utils.SendMessageAutoSplit("/ready はロビーでだけ使えます。", true, Title, player.PlayerId);
            return;
        }
        var on = ready.Add(player.PlayerId);
        if (on && ready.Count == 1) lastRemind = UnityEngine.Time.realtimeSinceStartup; // 最初の 1 人からすぐには出さない
        if (!on) ready.Remove(player.PlayerId);
        Logger.Info($"{player.Data?.PlayerName} : 準備OK {(on ? "オン" : "オフ")}", nameof(ReadyCheck));
        SendName(player);

        var total = Players.Count();
        var count = Players.Count(pc => ready.Contains(pc.PlayerId));
        Utils.SendMessageAutoSplit(on
            ? $"準備OKにしました。({count}/{total}人)\nもう一度 /ready で取り消し。全員そろうと自動で始まります。"
            : $"準備OKを取り消しました。({count}/{total}人)", true, Title, player.PlayerId);
        Check();
    }

    /// <summary>名前を変えた時などに、準備OK のマークを付け直す</summary>
    public static void Refresh(PlayerControl player)
    {
        if (player != null && ready.Contains(player.PlayerId))
            _ = new LateTask(() => { if (GameStates.IsLobby) SendName(player); }, 0.5f, "ReadyCheck.Refresh");
    }

    /// <summary>その人の名前(マーク付き・無し)をほかの人の画面に送る</summary>
    private static void SendName(PlayerControl player)
    {
        var name = player.Data?.PlayerName;
        if (string.IsNullOrEmpty(name)) return;
        var shown = LobbyTag.Decorate(player.PlayerId, name); // 鬼ごっこの鬼のマークも残す
        if (ready.Contains(player.PlayerId)) shown = Mark + shown;
        foreach (var seer in Players)
        {
            if (seer.AmOwner) continue; // ホストの画面は毎フレームの名前の表示で付ける
            var clientId = seer.GetClientId();
            if (clientId < 0) continue;
            NameSender.Enqueue(player, seer, clientId, shown, false);
        }
    }

    /// <summary>新しく入った人に、今の準備OK のマークを見せる</summary>
    public static void OnPlayerJoined()
    {
        if (!AmongUsClient.Instance.AmHost || ready.Count == 0) return;
        _ = new LateTask(() =>
        {
            if (!GameStates.IsLobby) return;
            foreach (var pc in Players.Where(p => ready.Contains(p.PlayerId)).ToArray()) SendName(pc);
            Check();
        }, 2f, "ReadyCheck.Join");
        Check(); // 準備OK でない人が増えたので、カウントダウンを止める
    }

    /// <summary>抜けた人の準備OK を外す</summary>
    public static void OnPlayerLeft(byte playerId)
    {
        ready.Remove(playerId);
        _ = new LateTask(Check, 0.5f, "ReadyCheck.Left");
    }

    /// <summary>全員が準備OK なら開始する。そろっていないのに準備OK で始めたカウントダウンがあれば止める</summary>
    private static void Check()
    {
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsLobby || GameStartManager.Instance == null) return;
        var players = Players.ToArray();
        var allReady = players.Length > 0 && players.All(pc => ready.Contains(pc.PlayerId));
        var gsm = GameStartManager.Instance;
        if (allReady && gsm.startState == GameStartManager.StartingStates.NotStarting)
        {
            Logger.Info($"全員({players.Length}人)が準備OKなので開始します", nameof(ReadyCheck));
            Utils.SendMessageAutoSplit($"全員({players.Length}人)が準備OKになったので、5秒後に始まります。", true, Title);
            gsm.BeginGame();
            startedByReady = gsm.startState == GameStartManager.StartingStates.Countdown;
        }
        else if (!allReady && startedByReady && GameStates.IsCountDown)
        {
            Logger.Info("準備OKでない人がいるので開始を止めました", nameof(ReadyCheck));
            gsm.ResetStartState();
            startedByReady = false;
            Utils.SendMessageAutoSplit("準備OKでない人がいるので、開始を止めました。", true, Title);
        }
    }

    /// <summary>試合が始まる時に呼ぶ。マークを外して元の名前に戻す(次のロビーでは全員準備OKでない状態から)</summary>
    public static void OnGameStart()
    {
        startedByReady = false;
        if (ready.Count == 0) return;
        var marked = Players.Where(pc => ready.Contains(pc.PlayerId)).ToArray();
        ready.Clear();
        foreach (var pc in marked) SendName(pc);
    }
}
