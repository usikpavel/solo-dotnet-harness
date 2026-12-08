using System.Text.Json;
using System.Xml.Linq;

namespace Check.Features.Run;

/// <summary>
/// Сверка `THIRD-PARTY-NOTICES.md` с зависимостями: каждый прямой `PackageReference` и каждый пакет
/// из `project.assets.json` должен быть в таблице уведомлений. Иначе файл протухает молча.
/// </summary>
public static class LicenseNoticesCheck
{
    public const string FileName = "THIRD-PARTY-NOTICES.md";
    const int MaxReported = 10;

    public static CheckOutcome Run(string repoRoot)
    {
        var file = Path.Combine(repoRoot, FileName);
        if (!File.Exists(file))
            return new CheckOutcome("licenses", true, $"{FileName} не найден");

        var listed = ReadListedPackages(file);
        if (listed.Count == 0)
            return new CheckOutcome("licenses", true, $"{FileName}: таблица пакетов пуста");

        var required = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var problems = new List<string>();
        foreach (var project in EnumerateProjects(repoRoot))
        {
            try
            {
                foreach (var id in DirectPackages(project))
                    required.Add(id);
            }
            catch (Exception exception) when (exception is IOException or System.Xml.XmlException)
            {
                problems.Add($"{Path.GetRelativePath(repoRoot, project)}: {exception.Message}");
            }
        }

        foreach (var assets in EnumerateAssets(repoRoot))
        {
            try
            {
                foreach (var id in AssetPackages(assets))
                    required.Add(id);
            }
            catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
            {
                problems.Add($"{Path.GetRelativePath(repoRoot, assets)}: {exception.Message}");
            }
        }

        problems.AddRange(required.Where(id => !listed.Contains(id)).Select(id => $"нет в уведомлениях: {id}"));

        if (problems.Count == 0)
            return new CheckOutcome("licenses", false, $"{listed.Count} пакетов, все {required.Count} упомянуты");

        var shown = problems.Take(MaxReported).ToArray();
        var tail = problems.Count > shown.Length ? $"; и ещё {problems.Count - shown.Length}" : string.Empty;
        return new CheckOutcome("licenses", true, string.Join("; ", shown) + tail);
    }

    /// <summary>Пакеты из таблицы `## NuGet packages`; заголовок и разделитель пропускаются.</summary>
    static HashSet<string> ReadListedPackages(string file)
    {
        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var inPackages = false;
        var inTable = false;
        foreach (var line in File.ReadLines(file))
        {
            var trimmed = line.Trim();
            if (trimmed.Equals("## NuGet packages", StringComparison.OrdinalIgnoreCase))
            {
                inPackages = true;
                continue;
            }

            if (!inPackages)
                continue;

            if (!trimmed.StartsWith('|'))
            {
                if (inTable)
                    break;
                continue;
            }

            var cells = trimmed.Split('|', StringSplitOptions.TrimEntries);
            if (cells.Length < 3)
                continue;

            var first = cells[1].Trim('`');
            if (first.Equals("Package", StringComparison.OrdinalIgnoreCase))
            {
                inTable = true;
                continue;
            }

            if (!inTable || first.All(character => character is '-' or ':' or ' '))
                continue;

            if (first.Length > 0)
                listed.Add(first);
        }

        return listed;
    }

    static IEnumerable<string> DirectPackages(string project)
    {
        var document = XDocument.Load(project);
        return document.Descendants()
            .Where(element => element.Name.LocalName == "PackageReference")
            .Select(element => element.Attribute("Include")?.Value)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!);
    }

    static IEnumerable<string> AssetPackages(string assetFile)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(assetFile));
        if (!document.RootElement.TryGetProperty("libraries", out var libraries))
            yield break;

        foreach (var library in libraries.EnumerateObject())
        {
            if (!library.Value.TryGetProperty("type", out var type) || type.GetString() != "package")
                continue;

            var key = library.Name;
            var slash = key.IndexOf('/');
            if (slash > 0)
                yield return key[..slash];
        }
    }

    static IEnumerable<string> EnumerateProjects(string repoRoot) =>
        Directory.EnumerateFiles(repoRoot, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !IsUnder(path, "bin") && !IsUnder(path, "obj") && !IsUnderRoot(repoRoot, path, "Temp"));

    static IEnumerable<string> EnumerateAssets(string repoRoot) =>
        Directory.EnumerateFiles(repoRoot, "project.assets.json", SearchOption.AllDirectories)
            .Where(path => !IsUnder(path, "bin") && !IsUnderRoot(repoRoot, path, "Temp"));

    static bool IsUnder(string path, string directory) =>
        path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Contains(directory, StringComparer.OrdinalIgnoreCase);

    /// <summary>True when <paramref name="directory"/> is the top-level folder under the repo root.</summary>
    static bool IsUnderRoot(string repoRoot, string path, string directory) =>
        Path.GetRelativePath(repoRoot, path)
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .FirstOrDefault() is { } first
        && first.Equals(directory, StringComparison.OrdinalIgnoreCase);
}
