using System.CommandLine;
using DotnetBuild.Common;
using DotnetBuild.Features.Cli;
using DotnetBuild.Features.Output;

namespace DotnetBuild.Features.All;

/// <summary>
/// `all`: сборка каждого проекта решения по отдельности. Нужно потому, что обычная сборка решения
/// падает на COM-проекте (MSB4803) и до остальных не доходит, поэтому их ошибки не видны.
/// По умолчанию с `-t:Rebuild`: инкрементальная сборка может счесть проект актуальным и не показать
/// ошибки анализаторов (IDE0005 и прочие).
/// </summary>
public static class AllCommand
{
    static readonly string[] DefaultExcludes = ["MsOfficeHelpers", "Declaracia.Interop"];

    public static Command Create(RepoPaths paths)
    {
        var onlyOption = new Option<string?>("--only", "-Only") { Description = "Собирать только проекты, в имени которых есть подстрока." };
        var excludeOption = new Option<string[]>("--exclude", "-Exclude")
        {
            Description = "Не собирать проекты с подстрокой (по умолчанию COM: MsOfficeHelpers, Declaracia.Interop).",
            Arity = ArgumentArity.ZeroOrMore,
        };
        var warningsOption = CliOptions.Warnings();
        var noRebuildOption = new Option<bool>("--no-rebuild", "-NoRebuild") { Description = "Без Rebuild: быстрее, но инкрементальная сборка может скрыть ошибки анализаторов." };
        var configurationOption = CliOptions.Configuration();
        var maxLinesOption = CliOptions.MaxLines(40);

        var command = new Command("all", "Собрать каждый проект решения по отдельности");
        command.Options.Add(onlyOption);
        command.Options.Add(excludeOption);
        command.Options.Add(warningsOption);
        command.Options.Add(noRebuildOption);
        command.Options.Add(configurationOption);
        command.Options.Add(maxLinesOption);
        command.SetAction(parse =>
        {
            var configuredExcludes = parse.GetValue(excludeOption) ?? [];
            return Execute(
                paths,
                parse.GetValue(onlyOption),
                configuredExcludes.Length > 0 ? configuredExcludes : DefaultExcludes,
                parse.GetValue(warningsOption),
                parse.GetValue(noRebuildOption),
                CliOptions.ParseConfiguration(parse.GetValue(configurationOption)!),
                parse.GetValue(maxLinesOption));
        });

        return command;
    }

    public static int Execute(
        RepoPaths paths,
        string? only,
        IReadOnlyList<string> excludes,
        bool warnings,
        bool noRebuild,
        string configuration,
        int maxLines)
    {
        var projects = SelectProjects(paths, only, excludes);
        if (projects.Count == 0)
            throw new InvalidOperationException("No projects to build (check --only / --exclude)");

        var results = new List<(string Name, int Exit, IReadOnlyList<string> Issues)>();
        var logLines = new List<string>();

        for (var index = 0; index < projects.Count; index++)
        {
            var project = projects[index];
            var name = Path.GetFileNameWithoutExtension(project);
            Console.WriteLine($"[{index + 1}/{projects.Count}] {name}");

            var arguments = new List<string>
            {
                "build", project,
                "-c", configuration,
                "-nologo", "-v:m",
                "-p:BuildProjectReferences=false",
            };
            if (!noRebuild)
                arguments.Add("-t:Rebuild");

            var result = DotnetRunner.Run(paths.Root, arguments);
            var issues = OutputFilter.BuildIssues(result.Lines, warnings);

            logLines.Add($"=== {name} | exit {result.ExitCode} | issues {issues.Count} ===");
            logLines.AddRange(result.Lines);
            results.Add((name, result.ExitCode, issues));
        }

        var logFile = paths.LogFile("all");
        File.WriteAllLines(logFile, logLines);

        var failed = results.Where(result => result.Exit != 0).ToList();

        Console.WriteLine();
        Console.WriteLine($"== all ({configuration}) | projects {results.Count} | failed {failed.Count} ==");
        Console.WriteLine();

        foreach (var result in results)
        {
            var mark = result.Exit == 0 ? "ok  " : "FAIL";
            Console.WriteLine($"  {mark}  {result.Name,-42} issues: {result.Issues.Count}");
        }

        foreach (var result in failed)
        {
            Console.WriteLine();
            Console.WriteLine($"--- {result.Name} ({result.Issues.Count} issue(s)) ---");

            var shown = CompactWriter.Trim(result.Issues, maxLines);
            foreach (var line in shown)
                Console.WriteLine(line);
        }

        Console.WriteLine();
        Console.WriteLine($"full log: {logFile}");

        return failed.Count > 0 ? 1 : 0;
    }

    static List<string> SelectProjects(RepoPaths paths, string? only, IReadOnlyList<string> excludes)
    {
        if (!Directory.Exists(paths.SourceDir))
            throw new InvalidOperationException($"Нет каталога кода: {paths.SourceDir}");

        var tools = Path.Combine(paths.Root, "Tools");
        var projects = Directory
            .EnumerateFiles(paths.SourceDir, "*.csproj", SearchOption.AllDirectories)
            .Where(project => !project.Contains("\\obj\\", StringComparison.OrdinalIgnoreCase)
                              && !project.Contains("\\_TestApps\\", StringComparison.OrdinalIgnoreCase)
                              && !IsUnder(project, tools))
            .OrderBy(project => project, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (!string.IsNullOrEmpty(only))
            projects = projects.Where(project => Name(project).Contains(only, StringComparison.OrdinalIgnoreCase)).ToList();

        foreach (var exclude in excludes)
            projects = projects.Where(project => !Name(project).Contains(exclude, StringComparison.OrdinalIgnoreCase)).ToList();

        return projects;
    }

    static bool IsUnder(string path, string directory)
        => path.StartsWith(Path.TrimEndingDirectorySeparator(directory) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    static string Name(string project) => Path.GetFileNameWithoutExtension(project);
}
