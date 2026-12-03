using System.Text;

namespace Check.Features.Run;

/// <summary>
/// Проверка frontmatter проектных skills: `name`, `description` и блок `>-` вместо `: ` в значении.
/// Comate разбирает frontmatter js-yaml и молча пропускает файл, если разбор не удался.
/// </summary>
public static class SkillFrontmatterCheck
{
    const string FileName = "SKILL.md";
    const int MaxReported = 10;

    static readonly string[] BlockIndicators = [">-", ">", "|-", "|", ">+", "|+"];

    public static CheckOutcome Run(string repoRoot)
    {
        var files = SkillFiles(repoRoot);
        if (files.Count == 0)
            return new CheckOutcome("skills", false, "файлов нет");

        var problems = files.SelectMany(file => Validate(repoRoot, file)).ToArray();
        if (problems.Length == 0)
            return new CheckOutcome("skills", false, $"frontmatter в порядке ({files.Count})");

        var shown = problems.Take(MaxReported).ToArray();
        var tail = problems.Length > shown.Length ? $"; и ещё {problems.Length - shown.Length}" : string.Empty;
        return new CheckOutcome("skills", true, string.Join("; ", shown) + tail);
    }

    static List<string> SkillFiles(string repoRoot)
        => Directories(Path.Combine(repoRoot, "Skills"))
            .Concat(Directories(Path.Combine(repoRoot, ".comate", "skills")))
            .Select(directory => Path.Combine(directory, FileName))
            .Where(File.Exists)
            .Order()
            .ToList();

    static IEnumerable<string> Directories(string root)
        => Directory.Exists(root)
            ? Directory.GetDirectories(root).Where(directory => !Path.GetFileName(directory).StartsWith('.'))
            : [];

    static IEnumerable<string> Validate(string repoRoot, string file)
    {
        var lines = File.ReadAllLines(file, Encoding.UTF8);
        var relative = Path.GetRelativePath(repoRoot, file);

        if (lines.Length == 0 || lines[0].Trim() != "---")
        {
            yield return $"{relative}:1 — нет frontmatter";
            yield break;
        }

        var end = Array.FindIndex(lines, 1, line => line.Trim() == "---");
        if (end < 0)
        {
            yield return $"{relative}:1 — frontmatter не закрыт";
            yield break;
        }

        var nameIndex = IndexOfKey(lines, 1, end, "name");
        var descriptionIndex = IndexOfKey(lines, 1, end, "description");
        var directory = Path.GetFileName(Path.GetDirectoryName(file) ?? string.Empty);

        if (nameIndex < 0)
            yield return $"{relative}:1 — нет name";
        else
        {
            var name = Value(lines[nameIndex]);
            if (name.Length == 0)
                yield return $"{relative}:{nameIndex + 1} — пустой name";
            else if (!string.Equals(name, directory, StringComparison.Ordinal))
                yield return $"{relative}:{nameIndex + 1} — name «{name}» не совпадает с каталогом «{directory}»";
        }

        if (descriptionIndex < 0)
        {
            yield return $"{relative}:1 — нет description";
            yield break;
        }

        var description = Value(lines[descriptionIndex]);
        if (description.Length == 0)
        {
            yield return $"{relative}:{descriptionIndex + 1} — пустой description";
            yield break;
        }

        if (BlockIndicators.Contains(description))
        {
            if (!HasBlockBody(lines, descriptionIndex + 1, end))
                yield return $"{relative}:{descriptionIndex + 1} — блок {description} без текста с отступом";
            yield break;
        }

        if (IsQuoted(description))
            yield break;

        if (description.Contains(": ", StringComparison.Ordinal))
            yield return $"{relative}:{descriptionIndex + 1} — `: ` в description: пиши блоком >-";
    }

    static int IndexOfKey(string[] lines, int from, int to, string key)
    {
        for (var index = from; index < to; index++)
        {
            if (lines[index].StartsWith($"{key}:", StringComparison.Ordinal))
                return index;
        }
        return -1;
    }

    static string Value(string line) => line[(line.IndexOf(':') + 1)..].Trim();

    static bool HasBlockBody(string[] lines, int from, int to)
        => lines[from..to].Any(line => line.Length > 0 && (line[0] == ' ' || line[0] == '\t'));

    static bool IsQuoted(string value)
        => value.Length >= 2
            && ((value[0] == '\'' && value[^1] == '\'') || (value[0] == '"' && value[^1] == '"'));
}
