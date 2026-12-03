using Tools.Common.Commands;

namespace Check.Features.Run;

/// <summary>
/// Сборка всех инструментов `Tools/` и прогон их тестов: одна команда вместо обхода каталогов.
/// Бинарник инструмента собирает `dotnet build` его проекта; тесты — свой `run.cmd` (TUnit).
/// </summary>
public static class ToolsCheck
{
    public static async Task<IReadOnlyList<CheckOutcome>> RunAsync(
        string repoRoot,
        CancellationToken cancellationToken)
    {
        var toolsRoot = Path.Combine(repoRoot, "Tools");
        var outcomes = new List<CheckOutcome>();

        foreach (var project in ProjectFiles(toolsRoot))
        {
            var result = await CommandRunner.RunAsync(
                "dotnet",
                ["build", project, "-c", "Release", "-nologo", "-v:q"],
                Path.GetDirectoryName(project),
                cancellationToken);
            outcomes.Add(Outcome($"build:{ProjectName(project)}", result));
        }

        foreach (var runCmd in TestRunners(toolsRoot))
        {
            var directory = Path.GetDirectoryName(runCmd)!;
            var result = await CommandRunner.RunToolAsync(directory, [], cancellationToken);
            outcomes.Add(Outcome($"tests:{Path.GetFileName(directory)}", result));
        }

        return outcomes;
    }

    /// <summary>Все проекты инструментов, кроме тестовых: тесты собираются вместе с прогоном.</summary>
    static IEnumerable<string> ProjectFiles(string toolsRoot)
        => Directory.EnumerateFiles(toolsRoot, "*.csproj", SearchOption.AllDirectories)
            .Where(file => !IsTestProject(file))
            .Where(file => !IsUnder(file, Path.Combine(toolsRoot, "serena-dotnet")))
            .Where(file => !IsUnder(file, Path.Combine(toolsRoot, "serena-proxy")))
            // Сам запускатор пересобирается только вручную: его exe занят текущим прогоном.
            .Where(file => !IsUnder(file, Path.Combine(toolsRoot, "tool-run")))
            // Себя `check` не пересобирает: его exe занят текущим прогоном.
            .Where(file => !IsUnder(file, Path.Combine(toolsRoot, "check")))
            .Order();

    static IEnumerable<string> TestRunners(string toolsRoot)
        => Directory.EnumerateFiles(toolsRoot, "run.cmd", SearchOption.AllDirectories)
            .Where(path => Path.GetFileName(Path.GetDirectoryName(path)!)
                .Contains("Tests", StringComparison.OrdinalIgnoreCase))
            // Тесты `check` собирают сам `check` — его exe занят текущим прогоном.
            .Where(path => !IsUnder(path, Path.Combine(toolsRoot, "check")))
            .Order();

    static bool IsTestProject(string project)
    {
        var name = Path.GetFileName(project);
        return name.Contains(".Tests", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("Tests.", StringComparison.OrdinalIgnoreCase);
    }

    static string ProjectName(string project)
    {
        var parts = Path.GetRelativePath(Path.GetDirectoryName(Path.GetDirectoryName(project)!)!, project);
        return parts.Replace('\\', '/');
    }

    static CheckOutcome Outcome(string name, ToolResult result)
    {
        if (result.Succeeded)
            return new CheckOutcome(name, false, "ok");

        var text = string.IsNullOrWhiteSpace(result.StandardError)
            ? result.StandardOutput
            : result.StandardError;
        var line = text.Trim().Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.Trim() ?? "(пусто)";
        return new CheckOutcome(name, true, $"код {result.ExitCode}: {line}");
    }

    static bool IsUnder(string path, string directory)
        => path.StartsWith(Path.TrimEndingDirectorySeparator(directory) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);
}
