using DotnetBuild.Common;

namespace DotnetBuild.Features.Build;

/// <summary>
/// Цель сборки: путь, файл или имя проекта. Повторяет поведение прежнего `dotnet-build.ps1`:
/// сначала проверяются `имя`, `<корень>/имя`, `<корень>/Source Code/имя`, затем поиск `<имя>.csproj`.
/// </summary>
public static class TargetResolver
{
    public static IReadOnlyList<string> Resolve(RepoPaths paths, IReadOnlyList<string> names) =>
        names.Count == 0
            ? [paths.Solution]
            : names.Select(name => ResolveOne(paths, name)).ToList();

    public static string ResolveOne(RepoPaths paths, string name)
    {
        foreach (var candidate in new[] { name, Path.Combine(paths.Root, name), Path.Combine(paths.SourceDir, name) })
        {
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
                continue;

            var full = Path.GetFullPath(candidate);
            return IsSolutionOrProject(full) ? full : FindProject(full);
        }

        var tools = Path.Combine(paths.Root, "Tools");
        var matches = Directory.Exists(paths.SourceDir)
            ? Directory.EnumerateFiles(paths.SourceDir, name + ".csproj", SearchOption.AllDirectories)
                .Where(file => !IsUnder(file, tools))
                .ToList()
            : [];

        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new InvalidOperationException($"Target not found: '{name}' (not a path and not a project name under '{paths.SourceDir}')"),
            _ => throw new InvalidOperationException($"Ambiguous project name '{name}': {string.Join(", ", matches)}"),
        };
    }

    static bool IsUnder(string path, string directory)
        => path.StartsWith(Path.TrimEndingDirectorySeparator(directory) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    static bool IsSolutionOrProject(string path) =>
        path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".sln", StringComparison.OrdinalIgnoreCase);

    /// <summary>Ближайший `.csproj` вверх по дереву от файла или каталога.</summary>
    static string FindProject(string path)
    {
        var directory = Directory.Exists(path) ? path : Path.GetDirectoryName(path);

        while (!string.IsNullOrEmpty(directory))
        {
            var found = Directory.EnumerateFiles(directory, "*.csproj").ToList();
            if (found.Count == 1)
                return found[0];
            if (found.Count > 1)
                throw new InvalidOperationException($"More than one .csproj in '{directory}': {string.Join(", ", found.Select(Path.GetFileName))}");

            var parent = Path.GetDirectoryName(directory);
            if (parent == directory)
                break;

            directory = parent;
        }

        throw new InvalidOperationException($"No .csproj found for '{path}'");
    }
}
