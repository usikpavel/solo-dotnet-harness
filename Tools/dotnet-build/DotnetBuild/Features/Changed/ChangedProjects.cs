using System.Xml.Linq;
using DotnetBuild.Common;
using Tools.Common.Commands;

namespace DotnetBuild.Features.Changed;

/// <summary>
/// Изменённые файлы и затронутые проекты для `build --changed` и `test --changed`.
/// Инструменты `Tools/**` в цели не входят: их бинарник собирает свой `run.cmd` (правило «только run.cmd»).
/// </summary>
public static class ChangedProjects
{
    static readonly string[] SharedNames =
    [
        "Directory.Build.props", "Directory.Build.targets", ".editorconfig", "global.json", ".gitattributes",
    ];

    public sealed record Result(
        IReadOnlyList<string> Projects,
        bool WholeSolution,
        IReadOnlyList<string> ToolProjects);

    public static async Task<Result> ResolveAsync(
        RepoPaths paths,
        string baseBranch,
        CancellationToken cancellationToken)
    {
        var files = await FilesAsync(paths, baseBranch, cancellationToken);
        var projects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tools = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var whole = false;
        var toolsRoot = Path.Combine(paths.Root, "Tools");

        foreach (var file in files)
        {
            var rootFile = string.Equals(
                Path.GetDirectoryName(file), paths.Root, StringComparison.OrdinalIgnoreCase);
            var solutionFile = file.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase)
                               || file.EndsWith(".sln", StringComparison.OrdinalIgnoreCase);
            if ((rootFile && (solutionFile || SharedNames.Contains(Path.GetFileName(file), StringComparer.OrdinalIgnoreCase)))
                || (solutionFile && IsUnder(file, paths.SourceDir))
                || (solutionFile && SamePath(file, paths.Solution)))
            {
                whole = true;
                continue;
            }

            var project = FindProject(paths.Root, file);
            if (project is null)
                continue;

            if (IsUnder(project, toolsRoot))
                tools.Add(project);
            else
                projects.Add(project);
        }

        return new Result(projects.Order().ToArray(), whole, tools.Order().ToArray());
    }

    /// <summary>Тестовые проекты, которые прямо или транзитивно ссылаются на изменённые.</summary>
    public static IReadOnlyList<string> AffectedTests(RepoPaths paths, IReadOnlyList<string> projects)
    {
        var references = ProjectFiles(paths)
            .ToDictionary(file => file, file => References(file), StringComparer.OrdinalIgnoreCase);

        var affected = new HashSet<string>(projects, StringComparer.OrdinalIgnoreCase);
        var grew = true;
        while (grew)
        {
            grew = false;
            foreach (var (project, projectReferences) in references)
            {
                if (affected.Contains(project))
                    continue;
                if (!projectReferences.Any(affected.Contains))
                    continue;

                affected.Add(project);
                grew = true;
            }
        }

        return references.Keys
            .Where(IsTestProject)
            .Where(affected.Contains)
            .Order()
            .ToArray();
    }

    public static IReadOnlyList<string> ListTests(RepoPaths paths)
        => ProjectFiles(paths).Where(IsTestProject).Order().ToArray();

    /// <summary>Цели для `build --changed`: проекты решения, всё решение или пусто.</summary>
    public static async Task<IReadOnlyList<string>> ResolveTargetsAsync(
        RepoPaths paths,
        string baseBranch,
        CancellationToken cancellationToken)
    {
        var result = await ResolveAsync(paths, baseBranch, cancellationToken);
        if (result.ToolProjects.Count > 0)
        {
            Console.WriteLine(
                $"note: бинарники Tools собирает свой run.cmd: {string.Join(", ", result.ToolProjects.Select(Path.GetFileName))}");
        }

        if (result.WholeSolution)
            return [paths.Solution];

        if (result.Projects.Count == 0)
            Console.WriteLine("changed: в Source Code изменений нет");

        return result.Projects;
    }

    static async Task<IReadOnlyList<string>> FilesAsync(
        RepoPaths paths,
        string baseBranch,
        CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<string>();

        foreach (var arguments in new[]
                 {
                     new[] { "-C", paths.Root, "diff", "--name-only", "--diff-filter=ACMR", $"{baseBranch}...HEAD" },
                     new[] { "-C", paths.Root, "diff", "--name-only", "--diff-filter=ACMR" },
                     new[] { "-C", paths.Root, "ls-files", "--others", "--exclude-standard" },
                 })
        {
            var result = await CommandRunner.RunAsync("git", arguments, paths.Root, cancellationToken);
            if (!result.Succeeded)
                continue;

            foreach (var line in result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var full = Path.Combine(paths.Root, line.Trim());
                if (line.Trim().Length > 0 && File.Exists(full) && seen.Add(full))
                    files.Add(full);
            }
        }

        return files;
    }

    static IEnumerable<string> ProjectFiles(RepoPaths paths)
        => Directory.Exists(paths.SourceDir)
            ? Directory.EnumerateFiles(paths.SourceDir, "*.csproj", SearchOption.AllDirectories)
                .Where(file => !IsUnder(file, Path.Combine(paths.SourceDir, "bin"))
                               && !IsUnder(file, Path.Combine(paths.SourceDir, "obj"))
                               && !IsUnder(file, Path.Combine(paths.Root, "Tools")))
            : [];

    static IReadOnlyList<string> References(string project)
    {
        try
        {
            var directory = Path.GetDirectoryName(project)!;
            return XDocument.Load(project)
                .Descendants("ProjectReference")
                .Select(element => element.Attribute("Include")?.Value)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => Path.GetFullPath(Path.Combine(directory, value!)))
                .ToArray();
        }
        catch (Exception exception) when (exception is IOException or System.Xml.XmlException)
        {
            return [];
        }
    }

    static bool IsTestProject(string project)
    {
        var name = Path.GetFileName(project);
        return name.EndsWith(".Tests.csproj", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("Tests.", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("Test.", StringComparison.OrdinalIgnoreCase)
               || project.Split(Path.DirectorySeparatorChar).Contains("_Tests", StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Ближайший `.csproj` вверх от файла в пределах корня репозитория.</summary>
    static string? FindProject(string root, string file)
    {
        var directory = Path.GetDirectoryName(file);
        while (!string.IsNullOrEmpty(directory) && IsUnder(directory, root))
        {
            var found = Directory.EnumerateFiles(directory, "*.csproj").ToList();
            if (found.Count == 1)
                return found[0];

            directory = Path.GetDirectoryName(directory);
        }

        return null;
    }

    static bool IsUnder(string path, string directory)
        => path.StartsWith(Path.TrimEndingDirectorySeparator(directory) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    static bool SamePath(string left, string right)
        => Path.GetFullPath(left).Equals(Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
}
