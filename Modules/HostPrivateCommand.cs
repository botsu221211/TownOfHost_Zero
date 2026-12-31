namespace TownOfHostZero.Modules;

/// <summary>
/// ホストの /cmd 付きコマンド (TOH_Zero)
/// ホストが先頭に /cmd を付けてコマンドを打った時は、そのコマンドが出すメッセージを全員宛てにしない(ホストにだけ出す)。
/// /h ・ /h n ・ /l などはホストが打つと全員に出るが、/cmd /h のように打てば自分だけで確かめられる。
/// 特定の人宛てのメッセージ(/c など)はそのまま届ける
/// ただし、全員に知らせるためのコマンド(/say ・ 投票の開始と締め切り ・ キック など)は /cmd 付きでも全員に出す
/// </summary>
public static class HostPrivateCommand
{
    /// <summary>ホストの /cmd 付きコマンドを処理している間 true</summary>
    public static bool Active { get; private set; }

    /// <summary>/cmd 付きでも全員に出すコマンド(全員に知らせるのが目的のもの)</summary>
    private static readonly System.Collections.Generic.HashSet<string> Announce = new()
    {
        "/say",
        "/select", "/sl", "/ve",          // ロビー投票の開始・締め切り
        "/start", "/cs",                  // 開始・開始の取り消し
        "/kick", "/ban",
        "/end", "/廃村", "/mf", "/fm", "/ms", // 廃村・会議の操作
    };

    /// <summary>ホストのコマンドの処理を始める時に呼ぶ(/cmd 付きの時だけ有効)。args は /cmd を含めた打った言葉</summary>
    public static void Begin(bool hasCmdPrefix, string[] args)
    {
        Active = hasCmdPrefix && AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost;
        if (Active && args != null && args.Length >= 2)
        {
            var cmd = Modules.ChatInput.ToHalfWidth(args[1]).ToLowerInvariant();
            if (!cmd.StartsWith("/")) cmd = "/" + cmd;
            bool voteEnd = cmd is "/vote" or "/vt" && args.Length >= 3 && Modules.ChatInput.ToHalfWidth(args[2]).ToLowerInvariant() == "end";
            if (Announce.Contains(cmd) || voteEnd) Active = false;
        }
        if (Active) Logger.Info("/cmd 付きのコマンド: メッセージはホストにだけ出す", nameof(HostPrivateCommand));
    }

    /// <summary>コマンドの処理が終わった時に呼ぶ(例外の時も)</summary>
    public static void End() => Active = false;

    /// <summary>全員宛て(byte.MaxValue)のメッセージを、/cmd 付きの間はホスト宛てに変える</summary>
    public static byte Redirect(byte sendTo)
    {
        if (!Active || sendTo != byte.MaxValue || PlayerControl.LocalPlayer == null) return sendTo;
        return PlayerControl.LocalPlayer.PlayerId;
    }
}
