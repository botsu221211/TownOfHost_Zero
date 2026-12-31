using System.Text;
using static TownOfHostZero.Translator;

namespace TownOfHostZero.Modules;

/// <summary>
/// /h のコマンド一覧 (TOH_Zero)。長い一覧を 1 度に出さず、よく使うものと番号付きの分け方を出して、/h 1 のように中身を見る。
/// 打った本人にだけ出す (前はホストの /h がホスト用コマンドまで全員に流れていた)
/// </summary>
public static class HelpText
{
    private const string Match = "試合中", Lobby = "ロビー", Role = "役職と設定", Record = "記録", Host = "ホスト用", Mod = "モデレーター用";

    public static void Show(PlayerControl player, string topic = "")
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        var isHost = player.AmOwner;
        var isMod = !isHost && Moderator.IsModerator(player);
        var sb = new StringBuilder("<size=70%><line-height=1.6pic>");
        switch (topic?.Trim().ToLowerInvariant())
        {
            case "1": case "試合": case Match: AddMatch(sb); break;
            case "2": case Lobby: AddLobby(sb, isHost); break;
            case "3": case "役職": case "設定": case Role: AddRole(sb); break;
            case "4": case Record: AddRecord(sb); break;
            case "5" when isHost: case "ホスト" when isHost: case Host when isHost: AddHost(sb); break;
            case "5" when isMod: case "モデレーター" when isMod: case Mod when isMod: AddMod(sb); break;
            case "all": case "全部":
                AddMatch(sb); AddLobby(sb, isHost); AddRole(sb); AddRecord(sb);
                if (isHost) AddHost(sb);
                if (isMod) AddMod(sb);
                break;
            default:
                sb.Append("<color=#ffd84d>■ よく使うコマンド</color>");
                Add(sb, "/g", "はじめての人向けの案内");
                Add(sb, "/m", GetString("Command.myrole"));
                Add(sb, "/mc", "自分の役職のやること(短く)");
                Add(sb, "/n", GetString("Command.now"));
                Add(sb, "/ready", "準備OK(全員そろうと始まる)");
                sb.Append("\n\n<color=#ffd84d>■ もっと見る</color>");
                sb.Append($"\n/h 1 {Match} ・ /h 2 {Lobby}\n/h 3 {Role} ・ /h 4 {Record}\n");
                if (isHost || isMod) sb.Append($"/h 5 {(isHost ? Host : Mod)} ・ ");
                sb.Append("/h all 全部");
                break;
        }
        // 1 通は 320 文字まで(タグも数える)。/h が 1 通に収まるように色はあまり付けない
        if (!isHost) sb.Append("\n先頭に /cmd を付けると、打った文が他の人に見えません");
        Utils.SendMessageAutoSplit(sb.ToString(), true, $"【{GetString("CommandList").TrimEnd(':')}】", player.PlayerId);
    }

    private static void Head(StringBuilder sb, string name, string color = "#b4e6a0")
        => sb.Append(sb.ToString().EndsWith(">") ? "" : "\n\n").Append($"<color={color}>■ {name}</color>");
    private static void Add(StringBuilder sb, string command, string text)
        => sb.Append($"\n{command} - {text}");

    private static void AddMatch(StringBuilder sb)
    {
        Head(sb, Match);
        Add(sb, "/m", GetString("Command.myrole"));
        Add(sb, "/mc", "やることカード(勝ち方・ボタン・気をつけること)");
        Add(sb, "/co 役職名", "全員に CO を出す");
        Add(sb, "/cl", "これまでの CO の一覧");
        Add(sb, "/c 色 内容", GetString("Command.privatemessage"));
        Add(sb, "/tc 内容", "自分の陣営の仲間だけに送る");
        Add(sb, "/lc 内容", "ラバーズの相手だけに送る");
        Add(sb, "/gh", "全員の役職・生死・死因(死んだ後だけ)");
        Add(sb, "/zeus 役職名", "ゼウスの天罰の役職を指定(会議中)");
        Add(sb, "/kf", GetString("Command.killflash"));
    }

    private static void AddLobby(StringBuilder sb, bool isHost)
    {
        Head(sb, Lobby);
        Add(sb, "/ready", "準備OK(もう一度で取り消し)。ホストも含めて全員そろうと自動で開始");
        Add(sb, "/rename 名前", isHost ? GetString("Command.rename") : "自分の名前を変える");
        Add(sb, "/hp I・M・C・N", "次の試合でその陣営が少しだけ当たりやすくなる");
        Add(sb, "/add 役職名", "指定闇鍋で好きな役職を入れる");
        Add(sb, "/vote 番号", "ロビー投票に投票する");
        Add(sb, "/timer", "ロビーが閉じるまでの残り時間");
        Add(sb, "/oni 秒数", "ロビーで鬼ごっこ(/oni stop で終了)");
        Add(sb, "/vo", GetString("Command.voice"));
        Add(sb, "/t 名前", GetString("Command.template"));
    }

    private static void AddRole(StringBuilder sb)
    {
        Head(sb, Role);
        Add(sb, "/h r 役職名", "役職・属性の説明を表示");
        Add(sb, "/n", GetString("Command.now"));
        Add(sb, "/n r", GetString("Command.n_roles"));
        Add(sb, "/n v", GetString("Command.n_vanilla"));
        Add(sb, "/h n", GetString("Command.h_now"));
        Add(sb, "/a r", "全ての役職を表示(設定に入っていない役職も)");
        sb.Append("\n後ろに陣営を付けると絞り込めます (例) /n r i ・ /a r c");
        sb.Append("\nI(インポスター) M(マッド) C(クルー) N(ニュートラル) U(コンビ) A(属性)");
    }

    private static void AddRecord(StringBuilder sb)
    {
        Head(sb, Record);
        Add(sb, "/l", GetString("Command.lastresult"));
        Add(sb, "/kl", GetString("Command.killlog"));
        Add(sb, "/me", "自分の成績カード");
        Add(sb, "/stats", "自分の統計(試合数・勝率・キル数など)");
        Add(sb, "/ts", "陣営ごとの勝率(人数別)");
        Add(sb, "/rb", "役職ごとの勝率(後ろに陣営も付けられる)");
        Add(sb, "/award", "自分の称号");
        Add(sb, "/rc", "自分の役職図鑑(ロビーのみ・後ろに陣営も付けられる)");
    }

    private static void AddHost(StringBuilder sb)
    {
        Head(sb, Host, "#ffb347");
        Add(sb, "/start 秒 ・ /cs", "開始 ・ 開始を止める");
        Add(sb, "/end", "廃村にする(Shift+Enter+L と同じ)");
        Add(sb, "/fm", "強制会議");
        Add(sb, "/mf", "会議を即座に終了する(Shift+Enter+M と同じ)");
        Add(sb, "/ms", "会議を強制スキップする(誰も追放されない)");
        Add(sb, "/bo", GetString("Command.killflashall") + "(暗転した人がいる時に。左Ctrl+K+L と同じ)");
        Add(sb, "/kill 対象", "その人を強制的に死亡させる");
        Add(sb, "/revive 対象", "死んだ人を生き返らせる(テスト用)");
        Add(sb, "/say 内容", "ホストとしてお知らせを出す");
        Add(sb, "/kick 対象 ・ /ban 対象", "キック ・ BAN");
        Add(sb, "/mod 対象", "モデレーターに追加・解除(/mod だけで一覧)");
        Add(sb, "/force 役職名", "その役職を毎試合必ず出す(もう一度で解除・/force だけで一覧)");
        Add(sb, "/map ・ /gr", "マップ・ゲームルールの一覧(ロビー投票)");
        Add(sb, "/select 番号,番号", "選んだもので投票を始める(全部は /select all)");
        Add(sb, "/ve", "投票を締め切って反映する");
        Add(sb, "/report 内容", "Discord のバグ報告に送る(試合のログ付き)");
        Add(sb, "/hidename 文字", "部屋のコードを隠す時の文字");
        Add(sb, "/mw 秒", "メッセージを送る間隔");
        Add(sb, "/winner", GetString("Command.winner"));
        Add(sb, "/version", "参加者の MOD のバージョン");
        Add(sb, "/dump", GetString("Command.dump"));
        sb.Append("\n対象は 色・ID・名前 のどれか。ほかのコマンドも /cmd を付けると自分にだけ出ます");
    }

    private static void AddMod(StringBuilder sb) => sb.Append(Moderator.HelpText());
}
