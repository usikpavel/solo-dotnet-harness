using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Tools.Common.Commands;
using Tools.Common.Repo;
using Tools.Harness;

namespace Check.Features.Run;

/// <summary>Итог одной проверки: имя, прошла ли, подробность для человека.</summary>
public sealed record CheckOutcome(string Name, bool Failed, string Detail);

/// <summary>
/// Прогоняет проверки правил: пробелы в диффе, ссылки, переводы строк, язык скриптов, свежесть инструментов.
/// Своей логики проверок нет — только запуск и сводка.
/// </summary>
public static class CheckRunner
{
    static readonly string[] TextTargets = ["AGENTS.md", "MEMORY.md", "Docs", "Tools", "Skills", "Issues", ".comate"];

    static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".mdr", ".cs", ".razor", ".csproj", ".props", ".targets", ".slnx", ".json",
        ".ps1", ".cmd", ".yml", ".yaml", ".txt", ".editorconfig", ".gitattributes",
    };

    /// <summary>Инструменты, которые запускают шаги проверок: шаг build проверяет, что они запускаются (`--help`).</summary>
    static readonly string[] RequiredTools = ["md", "issues", "text-eol"];

    public static async Task<IReadOnlyList<CheckOutcome>> RunAsync(
        string repoRoot,
        string baseBranch,
        bool changed,
        bool tools,
        CancellationToken cancellationToken,
        ILogger? logger = null)
    {
        if (tools)
            return await ToolsCheck.RunAsync(repoRoot, cancellationToken);

        IReadOnlyList<string> linksArguments = changed
            ? ["links", "check", "--root", repoRoot, "--changed", baseBranch]
            : ["links", "check", "--root", repoRoot];

        var outcomes = new List<CheckOutcome>
        {
            await RunStepAsync("build", logger,
                () => BuildToolsAsync(repoRoot, cancellationToken)),
            await RunStepAsync("whitespace", logger,
                () => GitWhitespaceAsync(repoRoot, cancellationToken)),
            await RunStepAsync("links", logger,
                () => ToolCheckAsync(repoRoot, "md", "links", linksArguments, cancellationToken)),
            await RunStepAsync("eol", logger,
                () => EolAsync(repoRoot, baseBranch, changed, cancellationToken, logger)),
            await RunStepAsync("skills", logger,
                () => Task.FromResult(SkillFrontmatterCheck.Run(repoRoot))),
            await RunStepAsync("scripts", logger,
                () => Task.FromResult(ScriptLanguageCheck.Run(repoRoot))),
            await RunStepAsync("licenses", logger,
                () => Task.FromResult(LicenseNoticesCheck.Run(repoRoot))),
            await RunStepAsync("ports", logger,
                () => Task.FromResult(PortsCheck.Run(repoRoot))),
            await RunStepAsync("review", logger,
                () => ToolCheckAsync(
                    repoRoot, "issues", "review",
                    ["status", "--strict", "--repo", repoRoot, "--base", baseBranch], cancellationToken)),
            await RunStepAsync("freshness", logger,
                () => FreshnessAsync(repoRoot, cancellationToken, logger)),
        };

        return outcomes;
    }

    public static bool HasFailures(IReadOnlyList<CheckOutcome> outcomes)
        => outcomes.Any(outcome => outcome.Failed);

    /// <summary>Логирует шаг и его длительность: по логу видно, какой шаг висит.</summary>
    static async Task<CheckOutcome> RunStepAsync(string name, ILogger? logger, Func<Task<CheckOutcome>> step)
    {
        logger?.LogInformation("check: {Step} — старт", name);
        var stopwatch = Stopwatch.StartNew();
        var outcome = await step();
        stopwatch.Stop();
        logger?.LogInformation(
            "check: {Step} — {Status} за {Elapsed} мс: {Detail}",
            name,
            outcome.Failed ? "ошибка" : "ok",
            stopwatch.ElapsedMilliseconds,
            outcome.Detail);
        return outcome;
    }

    /// <summary>Только текстовые файлы: бинарники и данные проверять нечем.</summary>
    public static IReadOnlyList<string> TextFiles(IEnumerable<string> files)
        => files
            .Where(file => TextExtensions.Contains(Path.GetExtension(file)))
            .ToArray();

    /// <summary>
    /// Инструменты проверок должны запускаться до прогона: `--help` — самый дешёвый запуск.
    /// `run.cmd` соберёт C#-инструмент или проверит глобальный (`textkit`, `issues`) и выйдет с кодом 0;
    /// сами проверки пойдут уже с `--no-build`.
    /// </summary>
    static async Task<CheckOutcome> BuildToolsAsync(string repoRoot, CancellationToken cancellationToken)
    {
        var failed = new List<string>();
        foreach (var directory in RequiredTools)
        {
            var toolRoot = Path.Combine(repoRoot, "Tools", directory);
            if (!File.Exists(Path.Combine(toolRoot, "run.cmd")))
            {
                continue;
            }

            var result = await HarnessToolRunner.RunToolAsync(
                toolRoot, ["--help"], cancellationToken, repoRoot, build: true);
            if (!result.Succeeded)
            {
                failed.Add(directory);
            }
        }

        return failed.Count == 0
            ? new CheckOutcome("build", false, "инструменты готовы")
            : new CheckOutcome("build", true, $"не запустились: {string.Join(", ", failed)}");
    }

    static async Task<CheckOutcome> GitWhitespaceAsync(string repoRoot, CancellationToken cancellationToken)
    {
        var result = await CommandRunner.RunAsync(
            "git",
            ["-C", repoRoot, "diff", "--check"],
            repoRoot,
            cancellationToken);
        return Outcome("whitespace", result, "Проблем нет.");
    }

    static async Task<CheckOutcome> ToolCheckAsync(
        string repoRoot,
        string directory,
        string name,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var toolRoot = Path.Combine(repoRoot, "Tools", directory);
        if (!File.Exists(Path.Combine(toolRoot, "run.cmd")))
            return new CheckOutcome(name, false, "инструмент не установлен");

        var result = await HarnessToolRunner.RunToolAsync(
            toolRoot,
            arguments,
            cancellationToken,
            repoRoot);
        return Outcome(name, result, "Проблем нет.");
    }

    /// <summary>Только существующие цели: в проекте может не быть MEMORY.md, Docs и других путей.</summary>
    public static IReadOnlyList<string> ExistingTargets(string repoRoot, IEnumerable<string> targets)
        => targets
            .Where(target =>
                File.Exists(Path.Combine(repoRoot, target))
                || Directory.Exists(Path.Combine(repoRoot, target)))
            .ToArray();

    static async Task<CheckOutcome> EolAsync(
        string repoRoot,
        string baseBranch,
        bool changed,
        CancellationToken cancellationToken,
        ILogger? logger)
    {
        var targets = changed
            ? TextFiles(await GitChanges.ChangedFilesAsync(repoRoot, baseBranch, cancellationToken))
            : TextTargets;

        var existing = ExistingTargets(repoRoot, targets);
        if (existing.Count == 0)
            return new CheckOutcome("eol", false, "целей нет");

        // Порциями: длинный список путей не влезает в командную строку cmd.exe (8191 символ).
        foreach (var chunk in existing.Chunk(20))
        {
            logger?.LogInformation("check: eol — порция: {Targets}", string.Join(", ", chunk));
            var result = await HarnessToolRunner.RunToolAsync(
                Path.Combine(repoRoot, "Tools", "text-eol"),
                [.. chunk, "--check"],
                cancellationToken,
                repoRoot);
            if (!result.Succeeded)
                return Outcome("eol", result, "Проблем нет.");
        }

        return new CheckOutcome("eol", false, "Проблем нет.");
    }

    /// <summary>Свежесть бинарников: устаревший инструмент — предупреждение, а не ошибка (собирает run.cmd).</summary>
    static async Task<CheckOutcome> FreshnessAsync(string repoRoot, CancellationToken cancellationToken, ILogger? logger)
    {
        var toolsRoot = Path.Combine(repoRoot, "Tools");
        var stale = new List<string>();

        foreach (var directory in Directory.GetDirectories(toolsRoot).Order())
        {
            if (!File.Exists(Path.Combine(directory, "run.cmd")))
                continue;

            logger?.LogDebug("check: freshness — {Tool}", Path.GetFileName(directory));
            var result = await HarnessToolRunner.RunToolAsync(
                Path.Combine(toolsRoot, "tool-run"),
                [directory, "--check"],
                cancellationToken,
                repoRoot);
            if (result.StandardOutput.Contains("fresh=false", StringComparison.Ordinal))
            {
                var exe = result.StandardOutput.Split('\n')
                    .Select(line => line.Trim())
                    .FirstOrDefault(line => line.StartsWith("exe=", StringComparison.Ordinal))?[4..];

                var locked = exe is not null && IsLocked(exe);
                stale.Add(locked ? $"{Path.GetFileName(directory)} (занято)" : Path.GetFileName(directory));
            }
        }

        return new CheckOutcome(
            "freshness",
            false,
            stale.Count == 0 ? "все бинарники свежие" : $"устарели (соберёт run.cmd): {string.Join(", ", stale)}");
    }

    /// <summary>Запущенный инструмент держит свой exe: собрать поверх него нельзя, работает старая сборка.</summary>
    static bool IsLocked(string path)
    {
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    static CheckOutcome Outcome(string name, ToolResult result, string okDetail)
    {
        if (result.Succeeded)
            return new CheckOutcome(name, false, okDetail);

        var detail = string.IsNullOrWhiteSpace(result.StandardError)
            ? LastLine(result.StandardOutput)
            : LastLine(result.StandardError);
        return new CheckOutcome(name, true, $"код {result.ExitCode}: {detail}");
    }

    static string LastLine(string text)
    {
        var lines = text.Trim().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return lines.Length == 0 ? "(пусто)" : lines[^1].Trim();
    }
}
