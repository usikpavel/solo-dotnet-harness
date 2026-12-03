namespace ExportGithub.Features.Export;

/// <summary>
/// Пути экспорта. По умолчанию публичный снимок собирается рядом с репозиторием в каталог
/// `&lt;репозиторий&gt; export-to-github`: правило проекта — не смешивать экспорт с рабочим деревом.
/// </summary>
public static class ExportPaths
{
    /// <summary>Путь по умолчанию от корня основного дерева: из worktree инструмент поднимается к нему.</summary>
    public static async Task<string> DefaultOutPathAsync(string repositoryRoot, CancellationToken cancellationToken)
    {
        var mainRoot = await new GitClient(repositoryRoot).MainRepositoryRootAsync(cancellationToken);
        return DefaultOutPath(mainRoot);
    }

    public static string DefaultOutPath(string repoRoot)
    {
        var full = Path.GetFullPath(repoRoot).TrimEnd(Path.DirectorySeparatorChar);
        var parent = Path.GetDirectoryName(full)
            ?? throw new InvalidOperationException($"у репозитория нет родительского каталога: {repoRoot}");
        return Path.Combine(parent, Path.GetFileName(full) + " export-to-github");
    }
}
