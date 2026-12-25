using System.CommandLine;
using DotnetBuild.Common;
using DotnetBuild.Features.Build;
using DotnetBuild.Features.Changed;
using DotnetBuild.Features.Cli;
using DotnetBuild.Features.Output;
using Tools.Common.Repo;

namespace DotnetBuild.Features.Tests;

/// <summary>
/// `test`: прогон тестов одного проекта или затронутых изменениями. Печатает только упавшие тесты и итог;
/// полный вывод — в `.out/test.log`. `--list` показывает тестовые проекты, `--changed` — затронутые.
/// </summary>
public static class TestCommand
{
    public static Command Create(RepoPaths paths)
    {
        var targetArgument = new Argument<string?>("target")
        {
            Description = "Проект с тестами (имя или путь) или файл; с --changed и --list не нужен.",
            Arity = ArgumentArity.ZeroOrOne,
        };
        var configurationOption = CliOptions.Configuration();
        var filterOption = new Option<string?>("--filter", "-Filter") { Description = "Фильтр: подстрока FullyQualifiedName, несколько — через запятую." };
        var excludeOption = new Option<string?>("--exclude", "-Exclude") { Description = "Исключить тесты с подстрокой (через запятую)." };
        var maxLinesOption = CliOptions.MaxLines(80);
        var noBuildOption = new Option<bool>("--no-build", "-NoBuild") { Description = "Не собирать перед прогоном." };
        var noRestoreOption = CliOptions.NoRestore();
        var noBuildRefsOption = CliOptions.NoBuildRefs();
        var noStaleCheckOption = CliOptions.NoStaleCheck();
        var forceOption = CliOptions.Force();
        var changedOption = new Option<bool>("--changed") { Description = "Гнать тестовые проекты, затронутые изменениями относительно базы." };
        var baseOption = new Option<string?>("--base", "-b") { Description = "База для --changed (по умолчанию — baseBranch из harness.json, иначе dev)." };
        var listOption = new Option<bool>("--list") { Description = "Показать тестовые проекты решения и выйти." };

        var command = new Command("test", "Прогон тестов одного проекта или затронутых изменениями");
        command.Arguments.Add(targetArgument);
        command.Options.Add(configurationOption);
        command.Options.Add(filterOption);
        command.Options.Add(excludeOption);
        command.Options.Add(maxLinesOption);
        command.Options.Add(noBuildOption);
        command.Options.Add(noRestoreOption);
        command.Options.Add(noBuildRefsOption);
        command.Options.Add(noStaleCheckOption);
        command.Options.Add(forceOption);
        command.Options.Add(changedOption);
        command.Options.Add(baseOption);
        command.Options.Add(listOption);
        command.SetAction((parse, cancellationToken) => ExecuteAsync(
            paths,
            parse.GetValue(targetArgument),
            CliOptions.ParseConfiguration(parse.GetValue(configurationOption)!),
            parse.GetValue(filterOption),
            parse.GetValue(excludeOption),
            parse.GetValue(noBuildOption),
            parse.GetValue(noRestoreOption),
            parse.GetValue(noBuildRefsOption),
            parse.GetValue(noStaleCheckOption),
            parse.GetValue(forceOption),
            parse.GetValue(maxLinesOption),
            parse.GetValue(changedOption),
            parse.GetValue(listOption),
            parse.GetValue(baseOption),
            cancellationToken));

        return command;
    }

    public static async Task<int> ExecuteAsync(
        RepoPaths paths,
        string? target,
        string configuration,
        string? filter,
        string? exclude,
        bool noBuild,
        bool noRestore,
        bool noBuildRefs,
        bool noStaleCheck,
        bool force,
        int maxLines,
        bool changed,
        bool list,
        string? baseOptionValue,
        CancellationToken cancellationToken)
    {
        if (list)
        {
            var tests = ChangedProjects.ListTests(paths);
            foreach (var test in tests)
                Console.WriteLine(Path.GetFileNameWithoutExtension(test));
            Console.WriteLine($"всего: {tests.Count}");
            return 0;
        }

        if (changed)
        {
            var change = await ChangedProjects.ResolveAsync(
                paths, BaseBranchResolver.Resolve(paths.Root, baseOptionValue), cancellationToken);
            if (change.ToolProjects.Count > 0)
            {
                Console.WriteLine(
                    $"note: тесты Tools гоняет свой run.cmd: {string.Join(", ", change.ToolProjects.Select(Path.GetFileName))}");
            }

            var tests = change.WholeSolution
                ? ChangedProjects.ListTests(paths)
                : ChangedProjects.AffectedTests(paths, change.Projects);
            if (tests.Count == 0)
            {
                Console.WriteLine("changed: затронутых тестовых проектов нет");
                return 0;
            }

            var code = 0;
            foreach (var test in tests)
            {
                var one = ExecuteOne(
                    paths, test, configuration, filter, exclude, noBuild, noRestore,
                    noBuildRefs, noStaleCheck, force, maxLines);
                if (one != 0)
                    code = one;
            }

            return code;
        }

        if (string.IsNullOrWhiteSpace(target))
        {
            Console.Error.WriteLine("test: укажите проект или используйте --changed / --list");
            return 1;
        }

        return ExecuteOne(
            paths, target, configuration, filter, exclude, noBuild, noRestore,
            noBuildRefs, noStaleCheck, force, maxLines);
    }

    /// <summary>Синхронный вход для `diff`: один прогон без новых режимов.</summary>
    public static int Execute(
        RepoPaths paths,
        string target,
        string configuration,
        string? filter,
        string? exclude,
        bool noBuild,
        bool noRestore,
        bool noBuildRefs,
        bool noStaleCheck,
        bool force,
        int maxLines)
        => ExecuteOne(
            paths, target, configuration, filter, exclude, noBuild, noRestore,
            noBuildRefs, noStaleCheck, force, maxLines);

    static int ExecuteOne(
        RepoPaths paths,
        string target,
        string configuration,
        string? filter,
        string? exclude,
        bool noBuild,
        bool noRestore,
        bool noBuildRefs,
        bool noStaleCheck,
        bool force,
        int maxLines)
    {
        var resolved = TargetResolver.Resolve(paths, [target]);
        if (resolved.Count != 1)
            throw new InvalidOperationException("test mode accepts exactly one target");

        if (!force)
        {
            var refusal = ToolTargets.Refusal(paths, resolved[0]);
            if (refusal is not null)
            {
                Console.Error.WriteLine(refusal);
                Console.Error.WriteLine(ToolTargets.Hint);
                return 2;
            }
        }

        var testingPlatform = TestingPlatformProject.IsTestingPlatform(resolved[0], paths.Root);
        if (testingPlatform && TestingPlatformFilter.Unsupported(filter, exclude) is { } unsupported)
        {
            Console.Error.WriteLine("test: " + unsupported);
            return 1;
        }

        if (noBuildRefs && !noStaleCheck && !noBuild)
        {
            var staleCode = new StaleReferences(paths).Rebuild(resolved, configuration);
            if (staleCode != 0)
                return staleCode;
        }

        if (testingPlatform)
            return ExecuteTestingPlatform(paths, resolved[0], configuration, filter, noBuild, noRestore, maxLines);

        var arguments = new List<string>
        {
            "test",
            resolved[0],
            "-c", configuration,
            "-nologo",
            "--logger", "console;verbosity=minimal",
        };

        var expression = TestFilterExpression.Build(filter, exclude);
        if (expression.Length > 0)
            arguments.AddRange(["--filter", expression]);
        if (noBuild)
            arguments.Add("--no-build");
        if (noRestore)
            arguments.Add("--no-restore");
        if (noBuildRefs)
            arguments.Add("-p:BuildProjectReferences=false");

        var logFile = paths.LogFile("test");
        var result = DotnetRunner.Run(paths.Root, arguments, logFile);

        var header = $"=== test {Path.GetFileName(resolved[0])} | {configuration} | exit {result.ExitCode} | raw {result.Lines.Count} line(s) ===";

        var lines = OutputFilter.FailedTests(result.Lines);
        if (lines.Count == 0 && result.ExitCode != 0)
            lines = result.Lines.TakeLast(20).ToList();

        CompactWriter.Write(lines, header, logFile, maxLines);
        return result.ExitCode;
    }

    /// <summary>
    /// MTP/TUnit: `dotnet test` на .NET 10 падает до запуска тестов, пока в `global.json` не включён новый
    /// опыт. Собираем проект обычным `dotnet build` и запускаем приложение тестов напрямую — так остаются
    /// `-Filter` (дерево тестов MTP), общий лог и код возврата.
    /// </summary>
    static int ExecuteTestingPlatform(
        RepoPaths paths,
        string project,
        string configuration,
        string? filter,
        bool noBuild,
        bool noRestore,
        int maxLines)
    {
        var logFile = paths.LogFile("test");

        if (!noBuild)
        {
            var buildArguments = new List<string> { "build", project, "-c", configuration, "--nologo" };
            if (noRestore)
                buildArguments.Add("--no-restore");

            var build = DotnetRunner.Run(paths.Root, buildArguments);
            if (build.ExitCode != 0)
            {
                File.WriteAllLines(logFile, build.Lines);
                var header = $"=== test {Path.GetFileName(project)} | {configuration} | build exit {build.ExitCode} | raw {build.Lines.Count} line(s) ===";
                var issues = OutputFilter.BuildIssues(build.Lines, withWarnings: false);
                if (issues.Count == 0)
                    issues = build.Lines.TakeLast(20).ToList();

                CompactWriter.Write(issues, header, logFile, maxLines);
                return build.ExitCode;
            }
        }

        var arguments = new List<string>
        {
            "run", "--project", project, "-c", configuration, "--no-build", "--no-launch-profile",
            "--", "--no-ansi", "--progress", "off",
        };
        var treeFilter = TestingPlatformFilter.Build(filter);
        if (treeFilter.Length > 0)
            arguments.AddRange(["--treenode-filter", treeFilter]);

        // `dotnet run` не принимает ключи MSBuild, поэтому `-maxcpucount` не добавляем.
        var result = DotnetRunner.Run(paths.Root, arguments, logFile, maxCpuCount: false);

        var runHeader = $"=== test {Path.GetFileName(project)} | {configuration} | exit {result.ExitCode} | raw {result.Lines.Count} line(s) ===";
        var lines = OutputFilter.FailedTests(result.Lines);
        if (lines.Count == 0 && result.ExitCode != 0)
            lines = result.Lines.TakeLast(20).ToList();

        CompactWriter.Write(lines, runHeader, logFile, maxLines);

        // Контракт инструмента — 0/1; MTP различает виды сбоя (2 — тесты, 8 — ноль тестов), но
        // вызывающему нужен один признак «красный».
        return result.ExitCode == 0 ? 0 : 1;
    }
}
