using TownOfHostZero.Roles.Core;

namespace TownOfHostZero.Modules;

/// <summary>
/// ホストの会議画面の名前は会議の始めに 1 回作るだけなので、会議中に変わった印と案内文をここで直す
/// (キルミー・保険屋)。客の画面は NotifyRoles で変わる
/// </summary>
public static class HostMeetingNames
{
    /// <summary>印を before の人から after の人に移して、ホスト自身の案内文を消す</summary>
    public static void MoveMark(string mark, byte before, byte after)
    {
        if (MeetingHud.Instance == null) return;
        foreach (var pva in MeetingHud.Instance.playerStates)
        {
            var pc = Utils.GetPlayerById(pva.PlayerId);
            if (pc == null) continue;
            if (pc.AmOwner)
            {
                var suffix = pva.PlayerIcon.transform.Find("SuffixTextMeeting");
                if (suffix != null) suffix.gameObject.SetActive(false);
            }
            if (before == after) continue;
            if (pc.PlayerId == before) pva.NameText.text = pva.NameText.text.Replace(mark, "");
            if (pc.PlayerId == after)
            {
                var name = pc.GetRealName(isMeeting: true);
                pva.NameText.text = pva.NameText.text.Replace(name, name + mark);
            }
        }
    }
}
