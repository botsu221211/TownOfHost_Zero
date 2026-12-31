namespace TownOfHostZero.Modules;

/// <summary>
/// はじめての人向けの案内 /guide (TOH_Zero)
/// ・「まずはこれだけ」の短いコマンド案内を、打った本人にだけ出す
/// </summary>
public static class BeginnerGuide
{
    private const string Title = "<color=#b4e6a0>【はじめての人へ】</color>";

    public static void Show(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        var text =
            "まずはこれだけ覚えればOK！\n" +
            "\n<color=yellow>/m</color> … 自分の役職の説明" +
            "\n<color=yellow>/mc</color> … 自分の役職のやること(短く)" +
            "\n<color=yellow>/n</color> … 今の部屋の設定(入っている役職)" +
            "\n<color=yellow>/l</color> … 前の試合の結果(みんなの役職)" +
            "\n<color=yellow>/ready</color> … 準備OK(全員そろうと始まる)" +
            "\n<color=yellow>/h</color> … ほかのコマンドの一覧" +
            "\n\n<size=80%>役職の名前で調べたい時は <color=yellow>/h r 役職名</color></size>";
        Utils.SendMessageAutoSplit(text, true, Title, player.PlayerId);
    }
}
