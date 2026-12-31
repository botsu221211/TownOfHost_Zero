using System.Text;

namespace TownOfHostZero.Modules;

/// <summary>
/// Switch でチャットの役職の説明が伏字 (＊＊＊) になることがあるので、説明を送る前に行を短く折り返す (TOH_Zero)。
///   ・1 行は 24 文字まで (色や大きさのタグ &lt;...&gt; は数えない)
///   ・1 行に数字は 5 つまで (数字の途中ではなるべく切らず、数字の前で改行する)
/// 折り返す所は、なるべく「、」「。」「・」や空白などの区切りの後にする。見た目が変わるだけで、試合には影響しない
/// </summary>
public static class SwitchSafeText
{
    public const int MaxChars = 24, MaxDigits = 5;
    /// <summary>区切りがこれより前にしか無ければ、区切りを使わずに 24 文字ちょうどで切る (短すぎる行を作らない)</summary>
    private const int MinSoftBreak = 12;

    public static string Wrap(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var lines = text.Split('\n');
        var sb = new StringBuilder(text.Length + 16);
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0) sb.Append('\n');
            WrapLine(lines[i], sb);
        }
        return sb.ToString();
    }

    private static void WrapLine(string line, StringBuilder output)
    {
        var cur = new StringBuilder();
        int chars = 0, digits = 0;
        // 今の行で最後に折り返せる所 (cur の中の位置・その時の文字数)
        int softPos = -1, softChars = 0;

        void NewLine()
        {
            output.Append(cur).Append('\n');
            cur.Clear();
            chars = digits = 0;
            softPos = -1;
        }
        // 区切りの所で折り返す (区切りの後ろは次の行へ持ち越す)
        void BreakAtSoft()
        {
            var rest = cur.ToString(softPos, cur.Length - softPos);
            cur.Length = softPos;
            NewLine();
            cur.Append(rest);
            Count(rest, out chars, out digits);
        }

        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            // タグ (<color=...> など) は数えずにそのまま
            if (ch == '<')
            {
                var end = line.IndexOf('>', i);
                if (end > i && end - i <= 60)
                {
                    cur.Append(line, i, end - i + 1);
                    i = end;
                    continue;
                }
            }
            var isDigit = IsDigit(ch);
            // 数字の始まり: この数字を入れると 5 つを超えるなら、数字の前で改行
            if (isDigit && (i == 0 || !IsDigit(PrevVisible(line, i))) && digits > 0 && digits + DigitRun(line, i) > MaxDigits)
            {
                if (softPos >= 0 && softChars >= MinSoftBreak) BreakAtSoft();
                else NewLine();
            }
            // 数字だけで 5 つを超える (長い数字): 途中で切るしかない
            if (isDigit && digits >= MaxDigits) NewLine();
            // 24 文字を超える
            if (chars >= MaxChars)
            {
                if (softPos >= 0 && softChars >= MinSoftBreak) BreakAtSoft();
                // 「)」「、」などを行の頭にしない: 前の 1 文字も一緒に次の行へ送る
                else if (IsNoLineStart(ch) && cur.Length > 1 && cur[^1] != '>')
                {
                    softPos = cur.Length - 1;
                    BreakAtSoft();
                }
                else NewLine();
            }
            // 行の頭の空白は消す (折り返した続き)
            if (chars == 0 && (ch == ' ' || ch == '　')) continue;
            cur.Append(ch);
            chars++;
            if (isDigit) digits++;
            if (IsSoftBreak(ch))
            {
                softPos = cur.Length;
                softChars = chars;
            }
        }
        output.Append(cur);
    }

    private static bool IsNoLineStart(char ch) => ch is '、' or '。' or '，' or '．' or ',' or '.' or '）' or ')' or '］' or ']' or '」' or '』' or '】' or 'ー' or 'ッ' or 'っ' or 'ャ' or 'ュ' or 'ョ' or 'ゃ' or 'ゅ' or 'ょ' or '！' or '？' or '!' or '?';

    private static bool IsDigit(char ch) => ch is >= '0' and <= '9' or >= '０' and <= '９';

    private static bool IsSoftBreak(char ch) => ch is '、' or '。' or '・' or '，' or '．' or ',' or ' ' or '　' or '/' or '／'
        or '）' or ')' or '］' or ']' or '」' or '』' or '】' or '：' or ':' or '！' or '!' or '？' or '?' or '×';

    /// <summary>i より前の、タグでない最後の文字 (無ければ空白)</summary>
    private static char PrevVisible(string line, int i)
    {
        for (var j = i - 1; j >= 0; j--)
        {
            if (line[j] == '>')
            {
                var start = line.LastIndexOf('<', j);
                if (start >= 0) { j = start; continue; }
            }
            return line[j];
        }
        return ' ';
    }

    /// <summary>i から続く数字の数 (「0.5」「1,000」のように間に . や , を挟んでも 1 つの数として数える)</summary>
    private static int DigitRun(string line, int i)
    {
        var n = 0;
        for (var j = i; j < line.Length; j++)
        {
            if (IsDigit(line[j])) { n++; continue; }
            if ((line[j] is '.' or ',' or '．') && j + 1 < line.Length && IsDigit(line[j + 1])) continue;
            break;
        }
        return n;
    }

    /// <summary>タグを除いた文字数と数字の数</summary>
    private static void Count(string s, out int chars, out int digits)
    {
        chars = digits = 0;
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '<')
            {
                var end = s.IndexOf('>', i);
                if (end > i && end - i <= 60) { i = end; continue; }
            }
            chars++;
            if (IsDigit(s[i])) digits++;
        }
    }
}
