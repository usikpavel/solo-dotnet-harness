using System.Net;
using System.Text.RegularExpressions;

namespace FetchSource.Features.Text;

/// <summary>
/// HTML в читаемый текст: скрипты и стили вырезаются, блочные теги дают перевод строки,
/// инлайновые склеиваются, сущности раскрываются, лишние пробелы и пустые строки убираются.
/// </summary>
public static class HtmlToText
{
    static readonly Regex ScriptStyle = new(@"<(script|style)[\s\S]*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex BlockEnd = new(@"</(p|div|li|tr|h[1-6]|ul|ol|table|blockquote)\s*>|<br\s*/?>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex Tag = new(@"<[^>]+>", RegexOptions.Compiled);
    static readonly Regex Spaces = new(@"[ \t\u00A0]+", RegexOptions.Compiled);
    static readonly Regex BlankLines = new(@"\n[ \t]*\n+", RegexOptions.Compiled);

    public static string Convert(string html)
    {
        var text = ScriptStyle.Replace(html, " ");
        text = BlockEnd.Replace(text, "\n");
        text = Tag.Replace(text, string.Empty);
        text = WebUtility.HtmlDecode(text);
        text = Spaces.Replace(text, " ");
        text = BlankLines.Replace(text, "\n");

        return text.Trim() + "\n";
    }
}
