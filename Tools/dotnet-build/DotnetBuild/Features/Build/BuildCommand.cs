using System.CommandLine;
using DotnetBuild.Common;
using DotnetBuild.Features.Changed;
using DotnetBuild.Features.Cli;
using DotnetBuild.Features.Output;
using Tools.Common.Repo;

namespace DotnetBuild.Features.Build;

/// <summary>
/// `build`: сборка решения (цели не указаны) или указанных проектов/файлов.
/// Печатает только ошибки и итог; полный вывод — в `.out/build.log`.
/// </summary>
public static class BuildCommand
{
    public static Command Create(RepoPaths paths)
    {
        var targetsArgument = new Argument<string[]>("targets")
        {
            Description = "Проекты (имена или пути) или файлы; пусто — всё решение.",
            Arity = ArgumentArity.ZeroOrMore,
        };
        var configurationOption = CliOptions.Configuration();
        var warningsOption = CliOptions.Warnings();
        var maxLinesOption = CliOptions.MaxLines(80);
        var noRestoreOption = CliOptions.NoRestore();
        var noBuildRefsOption = CliOptions.NoBuildRefs();
        var noStaleCheckOption = CliOptions.NoStaleCheck();
        var forceOption = CliOptions.Force();
        var changedOption = new Option<bool>("--changed") { Description = "Собрать только проекты, затронутые изменениями относительно базы." };
        var baseOption = new Option<string?>("--base", "-b") { Description = "База для --changed (по умолчанию — baseBranch из harness.json, иначе dev)." };

        var command = new Command("build", "Сборка решения или указанных целей");
        command.Arguments.Add(targetsArgument);
        command.Options.Add(configurationOption);
        command.Options.Add(warningsOption);
        command.Options.Add(maxLinesOption);
        command.Options.Add(noRestoreOption);
        command.Options.Add(noBuildRefsOption);
        command.Options.Add(noStaleCheckOption);
        command.Options.Add(forceOption);
        command.Options.Add(changedOption);
        command.Options.Add(baseOption);
        command.SetAction((parse, cancellationToken) => ExecuteAsync(
            paths,
            parse.GetValue(targetsArgument) ?? [],
            CliOptions.ParseConfiguration(parse.GetValue(configurationOption)!),
            parse.GetValue(warningsOption),
            parse.GetValue(noRestoreOption),
            parse.GetValue(noBuildRefsOption),
            parse.GetValue(noStaleCheckOption),
            parse.GetValue(forceOption),
            parse.GetValue(maxLinesOption),
            parse.GetValue(changedOption),
            parse.GetValue(baseOption),
            cancellationToken));

        return command;
    }

    public static async Task<int> ExecuteAsync(
        RepoPaths paths,
        IReadOnlyList<string> targets,
        string configuration,
        bool warnings,
        bool noRestore,
        bool noBuildRefs,
        bool noStaleCheck,
        bool force,
        int maxLines,
        bool changed,
        string? baseOptionValue,
        CancellationToken cancellationToken)
    {
        var resolved = changed
            ? await ChangedProjects.ResolveTargetsAsync(
                paths, BaseBranchResolver.Resolve(paths.Root, baseOptionValue), cancellationToken)
            : TargetResolver.Resolve(paths, targets);
        if (resolved.Count == 0)
            return 0;

        if (!force)
        {
            foreach (var target in resolved)
            {
                var refusal = ToolTargets.Refusal(paths, target);
                if (refusal is null)
                    continue;

                Console.Error.WriteLine(refusal);
                Console.Error.WriteLine(ToolTargets.Hint);
                return 2;
            }
        }

        if (noBuildRefs && !noStaleCheck)
        {
            var staleCode = new StaleReferences(paths).Rebuild(resolved, configuration);
            if (staleCode != 0)
                return staleCode;
        }

        var arguments = new List<string> { "build" };
        arguments.AddRange(resolved);
        arguments.AddRange(["-c", configuration, "-nologo", "-v:m"]);
        if (noRestore)
            arguments.Add("--no-restore");
        if (noBuildRefs)
            arguments.Add("-p:BuildProjectReferences=false");

        var logFile = paths.LogFile("build");
        var result = DotnetRunner.Run(paths.Root, arguments, logFile);

        var what = string.Join(' ', resolved.Select(Path.GetFileName));
        var header = $"=== build {what} | {configuration} | exit {result.ExitCode} | raw {result.Lines.Count} line(s) ===";

        var issues = OutputFilter.BuildIssues(result.Lines, warnings);
        if (issues.Count == 0 && result.ExitCode != 0)
            issues = result.Lines.TakeLast(20).ToList();

        var lines = issues.Concat(OutputFilter.Summary(result.Lines)).ToList();
        CompactWriter.Write(lines, header, logFile, maxLines);

        if (result.ExitCode != 0 && OutputFilter.LooksLikeMissingRestore(result.Lines))
            Console.WriteLine("hint: restore may be incomplete - rerun without --no-restore");

        return result.ExitCode;
    }
}
