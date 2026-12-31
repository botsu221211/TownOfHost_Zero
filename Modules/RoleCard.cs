using System.Text;
using AmongUs.GameOptions;
using TownOfHostZero.Roles.Core;
using TownOfHostZero.Roles.Core.Interfaces;
using static TownOfHostZero.Translator;

namespace TownOfHostZero.Modules;

/// <summary>
/// やることカード /card (TOH_Zero)。自分の役職の「勝ち方」「ボタンの使い方」「気をつけること」だけを短く、打った本人にだけ出す。
/// /m の長い説明を試合中に読み切れない人向け。自動では出さない (毎回出ると邪魔な人もいるので)。
/// ボタンは役職の作りから自動で書く。気をつけることは翻訳の「役職名Tip」があればそれ、無ければ /m の案内
/// </summary>
public static class RoleCard
{
    private const string Title = "<color=#ffd84d>【やることカード】</color>";

    public static void Show(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || player == null) return;
        if (!GameStates.IsInGame)
        {
            Utils.SendMessageAutoSplit("やることカードは試合中に使えます。", true, Title, player.PlayerId);
            return;
        }
        // 覚醒前の覚醒役職・自分をシェリフだと思っているバカシェリフには、/m と同じく本当の役職を見せない
        var unaware = AwakeningRole.IsUnaware(player);
        var role = AwakeningRole.ShownRole(player);
        var info = role.GetRoleInfo();
        var rc = unaware ? null : player.GetRoleClass();
        var sb = new StringBuilder();
        sb.Append(Utils.ColorString(Utils.GetRoleColor(role), unaware ? AwakeningRole.UnawareName : Utils.GetRoleName(role)));
        if (HasString($"{role}Info")) sb.Append("　<size=80%>").Append(GetString($"{role}Info")).Append("</size>");

        sb.Append("\n\n<color=#7dffa8>■ 勝ち方</color>\n").Append(role.GetCustomRoleTypes() switch
        {
            CustomRoleTypes.Impostor => "インポスター陣営。クルーを倒して、インポスターの数をクルー以上にすれば勝ち。",
            CustomRoleTypes.Madmate => "インポスター陣営の味方。インポスターが勝てば一緒に勝ち。",
            CustomRoleTypes.Crewmate => "クルー陣営。タスクを全部終わらせるか、インポスターを全員追放すれば勝ち。",
            _ => "この役職だけの勝ち方があります(くわしくは /m)。",
        });

        sb.Append("\n\n<color=#8ccfff>■ ボタン</color>");
        int lines = 0;
        void Line(string s) { sb.Append('\n').Append("・").Append(s); lines++; }
        if (rc is IKiller k)
        {
            if (k.CanUseKillButton()) Line("キルボタン … キル(役職によっては特別な技)");
            if (k.CanUseImpostorVentButton()) Line("ベント … 使える");
            if (k.CanUseSabotageButton()) Line("サボタージュ … 使える");
        }
        var baseRole = info?.BaseRoleType?.Invoke();
        string ability = null;
        try { ability = rc?.GetAbilityButtonText(); }
        catch (System.Exception ex) { Logger.Swallowed(ex); }
        var abilityName = baseRole switch
        {
            RoleTypes.Phantom => "ファントムのボタン",
            RoleTypes.Shapeshifter => "シェイプシフトのボタン",
            RoleTypes.Engineer => "ベントのボタン",
            RoleTypes.Scientist => "バイタルのボタン",
            RoleTypes.Tracker => "追跡のボタン",
            _ => null,
        };
        if (abilityName != null) Line($"{abilityName} … {(string.IsNullOrEmpty(ability) ? "能力を使う" : ability)}");
        if (rc != null && rc.UsePetAbility) Line("ペットを撫でる … 能力を使う");
        if (lines == 0) sb.Append("\n・特別なボタンはありません");

        sb.Append("\n\n<color=#ff9f7f>■ 気をつけること</color>\n")
          .Append(HasString($"{role}Tip") ? GetString($"{role}Tip") : "くわしい説明は <color=yellow>/m</color> で見られます。");
        Utils.SendMessageAutoSplit(sb.ToString(), true, Title, player.PlayerId);
    }
}
