using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Issues.Features.Ui;

/// <summary>Подраздел: заголовок третьего уровня внутри раздела и его якорь.</summary>
public sealed record MarkdownSubsection(string Anchor, string Title);

/// <summary>Раздел документа: заголовок второго уровня, его разметка и подразделы.</summary>
public sealed record MarkdownSection(
    string Slug,
    string Title,
    string Html,
    IReadOnlyList<MarkdownSubsection> Subsections);

/// <summary>Документ для просмотрщика: шапка и разделы по заголовкам второго уровня.</summary>
public sealed record MarkdownDocument(string HeaderHtml, IReadOnlyList<MarkdownSection> Sections);

/// <summary>
/// Минимальный markdown для просмотрщика: заголовки, списки (с вложенностью), таблицы, блоки кода,
/// цитаты, выделение и ссылки. Сначала экранируется весь текст, потом накладывается разметка —
/// сырой HTML из markdown не исполняется. Внешние ссылки остаются обычными ссылками: их открывает
/// браузер или почтовый клиент, сам просмотрщик по ним ничего не загружает; локальные помечаются
/// `data-file` и открываются приложением по умолчанию.
/// </summary>
public static class MarkdownRenderer
{
    private static readonly Regex HeadingLine = new(@"^(#{1,6})\s+(.*)$", RegexOptions.Compiled);
    private static readonly Regex RuleLine = new(@"^\s*(-{3,}|\*{3,}|_{3,})\s*$", RegexOptions.Compiled);
    private static readonly Regex OrderedItem = new(@"^(\s*)\d+[.)]\s+(.*)$", RegexOptions.Compiled);
    private static readonly Regex UnorderedItem = new(@"^(\s*)[-*+]\s+(.*)$", RegexOptions.Compiled);
    private static readonly Regex TableSeparator = new(
        @"^\s*\|?\s*:?-{2,}:?\s*(\|\s*:?-{2,}:?\s*)+\|?\s*$",
        RegexOptions.Compiled);
    private static readonly Regex CodeSpan = new(@"`([^`]+)`", RegexOptions.Compiled);
    private static readonly Regex Link = new(@"\[([^\]]+)\]\(([^)]+)\)", RegexOptions.Compiled);
    private static readonly Regex Bold = new(@"\*\*(.+?)\*\*", RegexOptions.Compiled);
    private static readonly Regex Strike = new(@"~~(.+?)~~", RegexOptions.Compiled);
    private static readonly Regex ItalicStar = new(@"(?<!\*)\*(?!\*)(.+?)(?<!\*)\*(?!\*)", RegexOptions.Compiled);
    private static readonly Regex ItalicUnderscore = new(@"(?<!_)_(?!_)(.+?)(?<!_)_(?!_)", RegexOptions.Compiled);
    private static readonly Regex Checkbox = new(@"^\[([ xX])\]\s+(.*)$", RegexOptions.Compiled);

    public static string Render(string markdown, string? baseDirectory = null)
        => RenderLines(SplitLines(markdown), baseDirectory, anchors: null);

    static string RenderLines(string[] lines, string? baseDirectory, IReadOnlyDictionary<int, string>? anchors)
    {
        var html = new StringBuilder();

        var index = 0;
        while (index < lines.Length)
        {
            if (string.IsNullOrWhiteSpace(lines[index]))
            {
                index++;
                continue;
            }

            if (IsFence(lines[index], out var language))
            {
                index = RenderCode(lines, index, language, html);
                continue;
            }

            if (TryHeading(lines[index], out var level, out var heading))
            {
                var marker = anchors is not null && anchors.TryGetValue(index, out var anchor)
                    ? $"<span id=\"{anchor}\" class=\"doc-anchor\"></span>"
                    : string.Empty;
                html.Append(marker).Append($"<h{level}>").Append(RenderInline(heading, baseDirectory)).Append($"</h{level}>");
                index++;
                continue;
            }

            if (RuleLine.IsMatch(lines[index]))
            {
                html.Append("<hr>");
                index++;
                continue;
            }

            if (lines[index].TrimStart().StartsWith('>'))
            {
                index = RenderQuote(lines, index, html, baseDirectory);
                continue;
            }

            if (IsListStart(lines[index]))
            {
                index = RenderList(lines, index, html, baseDirectory);
                continue;
            }

            if (IsTableStart(lines, index))
            {
                index = RenderTable(lines, index, html, baseDirectory);
                continue;
            }

            index = RenderParagraph(lines, index, html, baseDirectory);
        }

        return html.ToString();
    }

    /// <summary>
    /// Документ для просмотрщика: шапка (всё до первого `##`) и разделы по заголовкам второго уровня.
    /// Заголовок `##` остаётся в html раздела: на экране его скрывает панель, при печати он виден.
    /// </summary>
    public static MarkdownDocument RenderDocument(string markdown, string? baseDirectory = null)
    {
        var lines = SplitLines(markdown);
        var header = new List<string>();
        var sections = new List<MarkdownSection>();
        var body = new List<string>();
        var slugs = new Dictionary<string, int>(StringComparer.Ordinal);
        var inFence = false;
        string? currentTitle = null;

        foreach (var line in lines)
        {
            if (IsFence(line, out _))
            {
                inFence = !inFence;
            }

            if (!inFence && TryHeading(line, out var level, out var title) && level == 2)
            {
                FlushSection();
                currentTitle = title;
                body.Add(line);
                continue;
            }

            if (currentTitle is null)
            {
                header.Add(line);
            }
            else
            {
                body.Add(line);
            }
        }

        FlushSection();
        return new MarkdownDocument(Render(string.Join('\n', header), baseDirectory), sections);

        void FlushSection()
        {
            if (currentTitle is null)
            {
                return;
            }

            var slug = UniqueSlug(Slugify(currentTitle), slugs);
            var anchors = new Dictionary<int, string>();
            var subsections = new List<MarkdownSubsection>();
            var subSlugs = new Dictionary<string, int>(StringComparer.Ordinal);
            var fenceInBody = false;
            for (var index = 0; index < body.Count; index++)
            {
                if (IsFence(body[index], out _))
                {
                    fenceInBody = !fenceInBody;
                    continue;
                }

                if (fenceInBody || !TryHeading(body[index], out var level, out var title) || level != 3)
                {
                    continue;
                }

                var subSlug = UniqueSlug(Slugify(title), subSlugs);
                var anchor = "doc-sub-" + slug + "-" + subSlug;
                anchors[index] = anchor;
                subsections.Add(new MarkdownSubsection(anchor, title));
            }

            sections.Add(new MarkdownSection(
                slug,
                currentTitle,
                RenderLines(body.ToArray(), baseDirectory, anchors),
                subsections));
            body.Clear();
            currentTitle = null;
        }
    }

    /// <summary>Слаг раздела для адреса `#NNN/слаг`: нижний регистр, пробелы и знаки — дефис.</summary>
    static string Slugify(string title)
    {
        var slug = new StringBuilder(title.Length);
        var separator = false;
        foreach (var symbol in title.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(symbol))
            {
                slug.Append(symbol);
                separator = false;
            }
            else if (slug.Length > 0 && !separator)
            {
                slug.Append('-');
                separator = true;
            }
        }

        var value = slug.ToString().Trim('-');
        return value.Length > 0 ? value : "section";
    }

    /// <summary>Повторяющийся слаг получает числовой суффикс: ссылки, ссылки-2.</summary>
    static string UniqueSlug(string slug, Dictionary<string, int> counts)
    {
        if (counts.TryGetValue(slug, out var count))
        {
            count++;
            counts[slug] = count;
            return slug + "-" + count;
        }

        counts[slug] = 1;
        return slug;
    }

    static string[] SplitLines(string markdown)
        => markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

    /// <summary>Разметка одной строки без обёртки блока: используется в ячейках таблиц и пунктах списков.</summary>
    public static string RenderInline(string text, string? baseDirectory = null)
    {
        if (text.Length == 0)
        {
            return string.Empty;
        }

        var escaped = WebUtility.HtmlEncode(text);
        var codeSpans = new List<string>();
        escaped = CodeSpan.Replace(escaped, match =>
        {
            codeSpans.Add(match.Groups[1].Value);
            return $"\u0000{codeSpans.Count - 1}\u0000";
        });

        escaped = Link.Replace(escaped, match =>
            RenderLink(match.Groups[1].Value, match.Groups[2].Value.Trim(), baseDirectory));
        escaped = Bold.Replace(escaped, "<strong>$1</strong>");
        escaped = Strike.Replace(escaped, "<del>$1</del>");
        escaped = ItalicStar.Replace(escaped, "<em>$1</em>");
        escaped = ItalicUnderscore.Replace(escaped, "<em>$1</em>");

        for (var index = 0; index < codeSpans.Count; index++)
        {
            escaped = escaped.Replace($"\u0000{index}\u0000", $"<code>{codeSpans[index]}</code>");
        }

        return escaped;
    }

    static string RenderLink(string text, string url, string? baseDirectory)
    {
        var target = StripBrackets(url);
        if (target.Length == 0)
        {
            return text;
        }

        if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || target.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || target.StartsWith("//", StringComparison.Ordinal))
        {
            return $"<a href=\"{target}\" target=\"_blank\" rel=\"noopener noreferrer\">{text}</a>";
        }

        if (target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
        {
            return $"<a href=\"{target}\">{text}</a>";
        }

        if (target.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return $"<a href=\"{target}\" target=\"_blank\" rel=\"noopener noreferrer\">{text}</a>";
        }

        if (target.StartsWith('#'))
        {
            return $"{text} ({url})";
        }

        var missing = baseDirectory is not null && !IsFile(baseDirectory, target);
        var state = missing ? " class=\"link-missing\" title=\"файл не найден\"" : string.Empty;
        var note = missing
            ? " <span class=\"link-state\" title=\"файл не найден\"><span aria-hidden=\"true\">⚠</span> (файл не найден)</span>"
            : string.Empty;
        return $"<a href=\"#\"{state} data-file=\"{target}\">{text} <span class=\"link-path\">{target}</span></a>{note}";
    }

    /// <summary>Существует ли файл по цели ссылки; путь с кириллицей и пробелами проверяется на диске.</summary>
    static bool IsFile(string baseDirectory, string target)
    {
        try
        {
            var path = WebUtility.HtmlDecode(target).Replace('/', Path.DirectorySeparatorChar);
            return File.Exists(Path.GetFullPath(Path.Combine(baseDirectory, path)));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>Цель ссылки в markdown может быть в угловых скобках — так CommonMark задаёт пути с пробелами.</summary>
    static string StripBrackets(string url)
    {
        var target = url.Trim();
        return target.StartsWith("&lt;", StringComparison.Ordinal) && target.EndsWith("&gt;", StringComparison.Ordinal)
            ? target[4..^4]
            : target;
    }

    static bool IsFence(string line, out string language)
    {
        var trimmed = line.TrimStart();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            language = string.Empty;
            return false;
        }

        language = trimmed[3..].Trim();
        return true;
    }

    static int RenderCode(string[] lines, int start, string language, StringBuilder html)
    {
        var code = new StringBuilder();
        var index = start + 1;
        while (index < lines.Length && !lines[index].TrimStart().StartsWith("```", StringComparison.Ordinal))
        {
            code.AppendLine(lines[index]);
            index++;
        }

        var css = language.Length > 0 ? $" class=\"language-{WebUtility.HtmlEncode(language)}\"" : string.Empty;
        html.Append("<pre><code").Append(css).Append('>')
            .Append(WebUtility.HtmlEncode(code.ToString().TrimEnd('\r', '\n')))
            .Append("</code></pre>");
        return index < lines.Length ? index + 1 : index;
    }

    static bool TryHeading(string line, out int level, out string text)
    {
        var match = HeadingLine.Match(line);
        if (!match.Success)
        {
            level = 0;
            text = string.Empty;
            return false;
        }

        level = match.Groups[1].Value.Length;
        text = match.Groups[2].Value.Trim();
        return true;
    }

    static int RenderQuote(string[] lines, int start, StringBuilder html, string? baseDirectory)
    {
        var content = new List<string>();
        var index = start;
        while (index < lines.Length && lines[index].TrimStart().StartsWith('>'))
        {
            content.Add(lines[index].TrimStart()[1..].TrimStart());
            index++;
        }

        html.Append("<blockquote><p>")
            .Append(string.Join("<br>", content.Select(line => RenderInline(line, baseDirectory))))
            .Append("</p></blockquote>");
        return index;
    }

    static bool IsListStart(string line) => OrderedItem.IsMatch(line) || UnorderedItem.IsMatch(line);

    /// <summary>
    /// Список с вложенностью по отступу: вложенный список вставляется внутрь текущего пункта `<li>`.
    /// Порядок уровней задаётся отступом первой строки блока.
    /// </summary>
    static int RenderList(string[] lines, int start, StringBuilder html, string? baseDirectory)
    {
        var first = MatchItem(lines[start])!;
        var baseIndent = first.Indent;
        html.Append(first.Ordered ? "<ol>" : "<ul>");

        var index = start;
        var itemOpen = false;
        while (index < lines.Length)
        {
            var line = lines[index];
            if (string.IsNullOrWhiteSpace(line))
            {
                var next = NextNonEmpty(lines, index + 1);
                if (next < 0)
                {
                    break;
                }

                var nextItem = MatchItem(lines[next]);
                if (nextItem is null || nextItem.Indent < baseIndent)
                {
                    break;
                }

                index = next;
                continue;
            }

            var item = MatchItem(line);
            if (item is null)
            {
                if (itemOpen && IndentOf(line) > baseIndent)
                {
                    html.Append("<br>").Append(RenderInline(line.Trim(), baseDirectory));
                    index++;
                    continue;
                }

                break;
            }

            if (item.Indent < baseIndent)
            {
                break;
            }

            if (item.Indent > baseIndent)
            {
                index = RenderList(lines, index, html, baseDirectory);
                continue;
            }

            if (item.Ordered != first.Ordered)
            {
                break;
            }

            if (itemOpen)
            {
                html.Append("</li>");
            }

            html.Append("<li>").Append(RenderItemText(item.Text, baseDirectory));
            itemOpen = true;
            index++;
        }

        if (itemOpen)
        {
            html.Append("</li>");
        }

        html.Append(first.Ordered ? "</ol>" : "</ul>");
        return index;
    }

    static string RenderItemText(string text, string? baseDirectory)
    {
        var match = Checkbox.Match(text);
        if (!match.Success)
        {
            return RenderInline(text, baseDirectory);
        }

        var check = match.Groups[1].Value is "x" or "X" ? " checked" : string.Empty;
        return $"<input type=\"checkbox\" disabled{check}> {RenderInline(match.Groups[2].Value, baseDirectory)}";
    }

    static bool IsTableStart(string[] lines, int index)
        => index + 1 < lines.Length
            && lines[index].Contains('|')
            && TableSeparator.IsMatch(lines[index + 1]);

    static int RenderTable(string[] lines, int start, StringBuilder html, string? baseDirectory)
    {
        html.Append("<table><thead><tr>");
        foreach (var cell in SplitRow(lines[start]))
        {
            html.Append("<th>").Append(RenderInline(cell, baseDirectory)).Append("</th>");
        }

        html.Append("</tr></thead><tbody>");

        var index = start + 2;
        while (index < lines.Length && !string.IsNullOrWhiteSpace(lines[index]) && lines[index].Contains('|'))
        {
            html.Append("<tr>");
            foreach (var cell in SplitRow(lines[index]))
            {
                html.Append("<td>").Append(RenderInline(cell, baseDirectory)).Append("</td>");
            }

            html.Append("</tr>");
            index++;
        }

        html.Append("</tbody></table>");
        return index;
    }

    static IReadOnlyList<string> SplitRow(string line)
    {
        var trimmed = line.Trim().Trim('|');
        return trimmed.Split('|').Select(cell => cell.Trim()).ToList();
    }

    static int RenderParagraph(string[] lines, int start, StringBuilder html, string? baseDirectory)
    {
        var text = new StringBuilder();
        var index = start;
        while (index < lines.Length
            && !string.IsNullOrWhiteSpace(lines[index])
            && !IsBlockStart(lines, index))
        {
            if (text.Length > 0)
            {
                text.Append(' ');
            }

            text.Append(RenderInline(lines[index].TrimEnd(), baseDirectory));
            if (lines[index].EndsWith("  ", StringComparison.Ordinal))
            {
                text.Append("<br>");
            }

            index++;
        }

        html.Append("<p>").Append(text).Append("</p>");
        return index;
    }

    static bool IsBlockStart(string[] lines, int index)
    {
        var line = lines[index];
        return IsFence(line, out _)
            || HeadingLine.IsMatch(line)
            || RuleLine.IsMatch(line)
            || line.TrimStart().StartsWith('>')
            || IsListStart(line)
            || IsTableStart(lines, index);
    }

    static int NextNonEmpty(string[] lines, int start)
    {
        for (var index = start; index < lines.Length; index++)
        {
            if (!string.IsNullOrWhiteSpace(lines[index]))
            {
                return index;
            }
        }

        return -1;
    }

    static int IndentOf(string line)
    {
        var indent = 0;
        foreach (var symbol in line)
        {
            if (symbol == ' ')
            {
                indent++;
            }
            else if (symbol == '\t')
            {
                indent += 2;
            }
            else
            {
                break;
            }
        }

        return indent;
    }

    static ListItem? MatchItem(string line)
    {
        var ordered = OrderedItem.Match(line);
        if (ordered.Success)
        {
            return new ListItem(IndentOf(ordered.Groups[1].Value), true, ordered.Groups[2].Value);
        }

        var unordered = UnorderedItem.Match(line);
        return unordered.Success
            ? new ListItem(IndentOf(unordered.Groups[1].Value), false, unordered.Groups[2].Value)
            : null;
    }

    sealed record ListItem(int Indent, bool Ordered, string Text);
}
