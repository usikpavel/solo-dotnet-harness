namespace Crosslinks.Features.Check;

/// <summary>Файлы README репозитория: два языка (EN и RU) в корне.</summary>
public static class ReadmeFiles
{
    public const int RequiredCount = 2;

    public static IReadOnlyList<string> Enumerate(string repositoryRoot)
        => Directory.EnumerateFiles(repositoryRoot, "README*.md", SearchOption.TopDirectoryOnly)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    /// <summary>Русская ли это версия: по имени файла, а для основного README.md — по наличию README.en.md.</summary>
    public static bool IsRussian(string fileName, IReadOnlyList<string> allFiles)
    {
        var name = Path.GetFileName(fileName);
        if (name.Contains(".ru.", StringComparison.OrdinalIgnoreCase))
            return true;
        if (name.Contains(".en.", StringComparison.OrdinalIgnoreCase))
            return false;
        return allFiles.Any(path =>
            string.Equals(Path.GetFileName(path), "README.en.md", StringComparison.OrdinalIgnoreCase));
    }
}
