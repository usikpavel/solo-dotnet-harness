using System.CommandLine;
using System.ComponentModel;
using System.Text;
using Microsoft.Extensions.Logging;
using Tools.Common.Repo;
using Worktree.Common;
using Worktree.Common.Logging;
using Worktree.Features.Accept;
using Worktree.Features.Close;
using Worktree.Features.CleanTemp;
using Tools.Common.Text;
using Worktree.Features.Merge;
using Worktree.Features.Prune;
using Worktree.Features.Start;
using Worktree.Features.Status;
using Worktree.Features.Sync;

    ConsoleOutput.Utf8();

var settings = await LoadSettingsAsync(CancellationToken.None);
var root = new RootCommand("worktree — операции с рабочими деревьями задач");
root.Subcommands.Add(BuildStatusCommand(settings));
root.Subcommands.Add(BuildPruneCommand(settings));
root.Subcommands.Add(BuildStartCommand(settings));
root.Subcommands.Add(BuildSyncCommand(settings));
root.Subcommands.Add(BuildMergeCommand(settings));
root.Subcommands.Add(BuildAcceptCommand(settings));
root.Subcommands.Add(BuildCloseCommand(settings));
root.Subcommands.Add(BuildPathCommand(settings));
root.Subcommands.Add(BuildCleanTempCommand(settings));
root.SetAction(_ =>
{
    root.Parse(["--help"]).Invoke();
    return 1;
});

try
{
    return await root.Parse(args).InvokeAsync(
        new InvocationConfiguration { EnableDefaultExceptionHandler = false },
        CancellationToken.None);
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("worktree: отменено");
    return 1;
}
catch (GitException ex)
{
    Console.Error.WriteLine($"worktree: {ex.Message}");
    return 4;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"worktree: {ex.Message}");
    return 1;
}

static Command BuildStatusCommand(WorktreeSettings settings)
{
    var command = new Command("status", "Состояние рабочих деревьев и инстансов Serena.");
    var number = new Argument<string?>("number")
    {
        Description = "Номер задачи — показать только её дерево и наличие файла задачи.",
        Arity = ArgumentArity.ZeroOrOne,
    };
    var repo = RepoOption();
    var baseBranch = BaseOption(settings);
    var worktreesRoot = WorktreesRootOption();
    var json = JsonOption();
    var log = LogOption();
    var logLevel = LogLevelOption();
    command.Arguments.Add(number);
    command.Options.Add(repo);
    command.Options.Add(baseBranch);
    command.Options.Add(worktreesRoot);
    command.Options.Add(json);
    command.Options.Add(log);
    command.Options.Add(logLevel);

    command.SetAction(async (parse, cancellationToken) =>
    {
        using var loggerFactory = CreateLoggerFactory(parse.GetValue(log), parse.GetValue(logLevel));
        return await StatusCommand.ExecuteAsync(
            ResolveRepo(parse.GetValue(repo)),
            parse.GetValue(baseBranch) ?? settings.BaseBranch,
            parse.GetValue(worktreesRoot) ?? settings.WorktreesRoot,
            parse.GetValue(number),
            parse.GetValue(json),
            loggerFactory.CreateLogger("worktree.status"),
            cancellationToken);
    });

    return command;
}

static Command BuildCleanTempCommand(WorktreeSettings settings)
{
    var command = new Command("clean-temp", "Удалить из Temp рабочего дерева задачи файлы старше срока.");
    var number = new Argument<string>("number") { Description = "Номер задачи: 199." };
    var olderThan = new Option<int>("--older-than")
    {
        Description = "Сколько дней хранить файлы (по умолчанию 7).",
        DefaultValueFactory = _ => 7,
    };
    var dryRun = new Option<bool>("--dry-run") { Description = "Только показать, что будет удалено." };
    var repo = RepoOption();
    var worktreesRoot = WorktreesRootOption();
    var json = JsonOption();
    var log = LogOption();
    var logLevel = LogLevelOption();
    command.Arguments.Add(number);
    command.Options.Add(olderThan);
    command.Options.Add(dryRun);
    command.Options.Add(repo);
    command.Options.Add(worktreesRoot);
    command.Options.Add(json);
    command.Options.Add(log);
    command.Options.Add(logLevel);

    command.SetAction((parse, cancellationToken) => CleanTempCommand.ExecuteAsync(
        ResolveRepo(parse.GetValue(repo)),
        parse.GetValue(worktreesRoot) ?? settings.WorktreesRoot,
        settings.BaseBranch,
        parse.GetValue(number) ?? "",
        parse.GetValue(olderThan),
        parse.GetValue(dryRun),
        parse.GetValue(json),
        cancellationToken));

    return command;
}

static Command BuildPruneCommand(WorktreeSettings settings)
{
    var command = new Command("prune", "Убрать записи о снятых вручную деревьях и инстансы мёртвых корней.");
    var dryRun = new Option<bool>("--dry-run") { Description = "Только показать, что будет убрано." };
    var repo = RepoOption();
    var baseBranch = BaseOption(settings);
    var worktreesRoot = WorktreesRootOption();
    var json = JsonOption();
    var log = LogOption();
    var logLevel = LogLevelOption();
    command.Options.Add(dryRun);
    command.Options.Add(repo);
    command.Options.Add(baseBranch);
    command.Options.Add(worktreesRoot);
    command.Options.Add(json);
    command.Options.Add(log);
    command.Options.Add(logLevel);

    command.SetAction(async (parse, cancellationToken) =>
    {
        using var loggerFactory = CreateLoggerFactory(parse.GetValue(log), parse.GetValue(logLevel));
        return await PruneCommand.ExecuteAsync(
            ResolveRepo(parse.GetValue(repo)),
            parse.GetValue(baseBranch) ?? settings.BaseBranch,
            parse.GetValue(worktreesRoot) ?? settings.WorktreesRoot,
            parse.GetValue(dryRun),
            parse.GetValue(json),
            loggerFactory.CreateLogger("worktree.prune"),
            cancellationToken);
    });

    return command;
}

static Command BuildStartCommand(WorktreeSettings settings)
{
    var command = new Command("start", "Создать рабочее место задачи: ветка, дерево, файл задачи, сборка.");
    var number = new Argument<string>("number") { Description = "Номер задачи: 188 или 188.2." };
    var slug = new Option<string?>("--slug") { Description = "Слаг ветки и каталога: 2–3 английских слова (по умолчанию — транслитерация заголовка)." };
    var branch = new Option<string?>("--branch") { Description = "Имя ветки (по умолчанию — issue/<NNN>-<slug>)." };
    var noBuild = new Option<bool>("--no-build") { Description = "Не собирать дерево." };
    var repo = RepoOption();
    var baseBranch = BaseOption(settings);
    var worktreesRoot = WorktreesRootOption();
    var json = JsonOption();
    var log = LogOption();
    var logLevel = LogLevelOption();
    command.Arguments.Add(number);
    command.Options.Add(slug);
    command.Options.Add(branch);
    command.Options.Add(noBuild);
    command.Options.Add(repo);
    command.Options.Add(baseBranch);
    command.Options.Add(worktreesRoot);
    command.Options.Add(json);
    command.Options.Add(log);
    command.Options.Add(logLevel);

    command.SetAction(async (parse, cancellationToken) =>
    {
        using var loggerFactory = CreateLoggerFactory(parse.GetValue(log), parse.GetValue(logLevel));
        return await StartCommand.ExecuteAsync(
            ResolveRepo(parse.GetValue(repo)),
            parse.GetValue(baseBranch) ?? settings.BaseBranch,
            parse.GetValue(number) ?? "",
            parse.GetValue(slug),
            parse.GetValue(branch),
            parse.GetValue(worktreesRoot) ?? settings.WorktreesRoot,
            parse.GetValue(noBuild),
            parse.GetValue(json),
            loggerFactory.CreateLogger("worktree.start"),
            cancellationToken);
    });

    return command;
}

static Command BuildSyncCommand(WorktreeSettings settings)
{
    var command = new Command("sync", "Влить базу в ветку рабочего дерева и собрать его.");
    var number = new Argument<string?>("number")
    {
        Description = "Номер задачи (по умолчанию — дерево текущего каталога).",
        Arity = ArgumentArity.ZeroOrOne,
    };
    var path = new Option<string?>("--path") { Description = "Путь рабочего дерева." };
    var abort = new Option<bool>("--abort") { Description = "Отменить незавершённый merge." };
    var noBuild = new Option<bool>("--no-build") { Description = "Не собирать дерево." };
    var repo = RepoOption();
    var baseBranch = BaseOption(settings);
    var json = JsonOption();
    var log = LogOption();
    var logLevel = LogLevelOption();
    command.Arguments.Add(number);
    command.Options.Add(path);
    command.Options.Add(abort);
    command.Options.Add(noBuild);
    command.Options.Add(repo);
    command.Options.Add(baseBranch);
    command.Options.Add(json);
    command.Options.Add(log);
    command.Options.Add(logLevel);

    command.SetAction(async (parse, cancellationToken) =>
    {
        using var loggerFactory = CreateLoggerFactory(parse.GetValue(log), parse.GetValue(logLevel));
        return await SyncCommand.ExecuteAsync(
            ResolveRepo(parse.GetValue(repo)),
            parse.GetValue(baseBranch) ?? settings.BaseBranch,
            parse.GetValue(number),
            parse.GetValue(path),
            parse.GetValue(abort),
            parse.GetValue(noBuild),
            parse.GetValue(json),
            loggerFactory.CreateLogger("worktree.sync"),
            cancellationToken);
    });

    return command;
}

static Command BuildMergeCommand(WorktreeSettings settings)
{
    var command = new Command("merge", "Влить ветку задачи в базу из основного дерева (--no-ff).");
    var number = new Argument<string>("number") { Description = "Номер задачи." };
    var allowBehind = new Option<bool>("--allow-behind")
    {
        Description = "Влить, даже если ветка отстала от базы.",
    };
    var dryRun = new Option<bool>("--dry-run") { Description = "Только проверить, что будет влито." };
    var repo = RepoOption();
    var baseBranch = BaseOption(settings);
    var json = JsonOption();
    var log = LogOption();
    var logLevel = LogLevelOption();
    command.Arguments.Add(number);
    command.Options.Add(allowBehind);
    command.Options.Add(dryRun);
    command.Options.Add(repo);
    command.Options.Add(baseBranch);
    command.Options.Add(json);
    command.Options.Add(log);
    command.Options.Add(logLevel);

    command.SetAction(async (parse, cancellationToken) =>
    {
        using var loggerFactory = CreateLoggerFactory(parse.GetValue(log), parse.GetValue(logLevel));
        return await MergeCommand.ExecuteAsync(
            ResolveRepo(parse.GetValue(repo)),
            parse.GetValue(baseBranch) ?? settings.BaseBranch,
            parse.GetValue(number) ?? "",
            parse.GetValue(allowBehind),
            parse.GetValue(dryRun),
            parse.GetValue(json),
            loggerFactory.CreateLogger("worktree.merge"),
            cancellationToken);
    });

    return command;
}

static Command BuildCloseCommand(WorktreeSettings settings)
{
    var command = new Command("close", "Снять рабочее дерево: Serena, дерево, ветка.");
    var number = new Argument<string>("number") { Description = "Номер задачи." };
    var force = new Option<bool>("--force")
    {
        Description = "Снять даже невлитую ветку или грязное дерево (потери печатаются).",
    };
    var discardTemp = new Option<bool>("--discard-temp")
    {
        Description = "Снять вместе с содержимым Temp/.",
    };
    var keepBranch = new Option<bool>("--keep-branch") { Description = "Оставить ветку." };
    var dryRun = new Option<bool>("--dry-run") { Description = "Только показать план." };
    var repo = RepoOption();
    var baseBranch = BaseOption(settings);
    var json = JsonOption();
    var log = LogOption();
    var logLevel = LogLevelOption();
    command.Arguments.Add(number);
    command.Options.Add(force);
    command.Options.Add(discardTemp);
    command.Options.Add(keepBranch);
    command.Options.Add(dryRun);
    command.Options.Add(repo);
    command.Options.Add(baseBranch);
    command.Options.Add(json);
    command.Options.Add(log);
    command.Options.Add(logLevel);

    command.SetAction(async (parse, cancellationToken) =>
    {
        using var loggerFactory = CreateLoggerFactory(parse.GetValue(log), parse.GetValue(logLevel));
        return await CloseCommand.ExecuteAsync(
            ResolveRepo(parse.GetValue(repo)),
            parse.GetValue(baseBranch) ?? settings.BaseBranch,
            parse.GetValue(number) ?? "",
            parse.GetValue(force),
            parse.GetValue(discardTemp),
            parse.GetValue(keepBranch),
            parse.GetValue(dryRun),
            parse.GetValue(json),
            loggerFactory.CreateLogger("worktree.close"),
            cancellationToken);
    });

    return command;
}

static Command BuildAcceptCommand(WorktreeSettings settings)
{
    var command = new Command("accept", "После ревью: влить ветку в базу, снять дерево (--done — файл в Done).");
    var number = new Argument<string>("number") { Description = "Номер задачи." };
    var keepWorktree = new Option<bool>("--keep-worktree") { Description = "Остановиться после merge." };
    var discardTemp = new Option<bool>("--discard-temp") { Description = "Снять вместе с содержимым Temp/." };
    var dryRun = new Option<bool>("--dry-run") { Description = "Только проверить, что будет влито." };
    var done = new Option<bool>("--done") { Description = "Перенести файл задачи из Review в Issues/Done." };
    var repo = RepoOption();
    var baseBranch = BaseOption(settings);
    var json = JsonOption();
    var log = LogOption();
    var logLevel = LogLevelOption();
    command.Arguments.Add(number);
    command.Options.Add(keepWorktree);
    command.Options.Add(discardTemp);
    command.Options.Add(dryRun);
    command.Options.Add(done);
    command.Options.Add(repo);
    command.Options.Add(baseBranch);
    command.Options.Add(json);
    command.Options.Add(log);
    command.Options.Add(logLevel);

    command.SetAction(async (parse, cancellationToken) =>
    {
        using var loggerFactory = CreateLoggerFactory(parse.GetValue(log), parse.GetValue(logLevel));
        return await AcceptCommand.ExecuteAsync(
            ResolveRepo(parse.GetValue(repo)),
            parse.GetValue(baseBranch) ?? settings.BaseBranch,
            parse.GetValue(number) ?? "",
            parse.GetValue(keepWorktree),
            parse.GetValue(discardTemp),
            parse.GetValue(dryRun),
            parse.GetValue(done),
            parse.GetValue(json),
            loggerFactory.CreateLogger("worktree.accept"),
            cancellationToken);
    });

    return command;
}

static Command BuildPathCommand(WorktreeSettings settings)
{
    var command = new Command("path", "Путь рабочего дерева задачи и значение root для вызовов Serena.");
    var number = new Argument<string>("number") { Description = "Номер задачи: 188 или 188.2." };
    var repo = RepoOption();
    var baseBranch = BaseOption(settings);
    var worktreesRoot = WorktreesRootOption();
    var json = JsonOption();
    var log = LogOption();
    var logLevel = LogLevelOption();
    command.Arguments.Add(number);
    command.Options.Add(repo);
    command.Options.Add(baseBranch);
    command.Options.Add(worktreesRoot);
    command.Options.Add(json);
    command.Options.Add(log);
    command.Options.Add(logLevel);

    command.SetAction(async (parse, cancellationToken) =>
    {
        using var loggerFactory = CreateLoggerFactory(parse.GetValue(log), parse.GetValue(logLevel));
        return await Worktree.Features.Locate.PathCommand.ExecuteAsync(
            ResolveRepo(parse.GetValue(repo)),
            parse.GetValue(baseBranch) ?? settings.BaseBranch,
            parse.GetValue(worktreesRoot) ?? settings.WorktreesRoot,
            parse.GetValue(number) ?? "",
            parse.GetValue(json),
            loggerFactory.CreateLogger("worktree.path"),
            cancellationToken);
    });

    return command;
}

static string ResolveRepo(string? repo)
    => RepoLocator.Resolve(repo, AppContext.BaseDirectory)
        ?? throw new DirectoryNotFoundException("не найден корень репозитория (AGENTS.md)");

/// <summary>
/// Настройки дерева инструмента. Из рабочего дерева задачи общий `appsettings.Local.json` основного
/// дерева тоже читается — по тому же относительному пути к каталогу сборки.
/// </summary>
static async Task<WorktreeSettings> LoadSettingsAsync(CancellationToken cancellationToken)
{
    var exeDirectory = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
    var treeRoot = RepoLocator.Find(exeDirectory);
    if (treeRoot is null)
        return WorktreeSettings.Load();

    string? defaultTreeRoot = null;
    try
    {
        var entries = WorktreeListParser.Parse(
            await new GitClient(treeRoot).RunAsync(cancellationToken, "worktree", "list", "--porcelain"));
        if (entries.Count > 0)
            defaultTreeRoot = Path.GetFullPath(entries[0].Path);
    }
    catch (Exception ex) when (ex is GitException or Win32Exception or InvalidOperationException)
    {
        // git недоступен — настройки останутся только рядом с exe; команда сообщит об ошибке сама.
    }

    return WorktreeSettings.LoadForTree(exeDirectory, treeRoot, defaultTreeRoot);
}

static ILoggerFactory CreateLoggerFactory(string? logPath, LogLevel level)
{
    if (logPath is { Length: > 0 })
    {
        var writer = new StreamWriter(Path.GetFullPath(logPath), append: true) { AutoFlush = true };
        return LoggerFactory.Create(builder => builder
            .SetMinimumLevel(level)
            .AddProvider(new TextWriterLoggerProvider(writer, level)));
    }

    return LoggerFactory.Create(builder => builder
        .SetMinimumLevel(level)
        .AddProvider(new TextWriterLoggerProvider(Console.Error, level)));
}

static Option<string?> RepoOption() => new("--repo")
{
    Description = "Корень репозитория (по умолчанию — вверх от каталога exe до AGENTS.md).",
};

static Option<string> BaseOption(WorktreeSettings settings) => new("--base", "-b")
{
    Description = "Базовая ветка: относительно неё считается «влито» и «отстал».",
    DefaultValueFactory = _ => settings.BaseBranch,
};

static Option<string?> WorktreesRootOption() => new("--worktrees-root")
{
    Description = "Корень рабочих деревьев (по умолчанию — соседний каталог «.<репозиторий> worktrees»).",
};

static Option<bool> JsonOption() => new("--json") { Description = "Вывести JSON." };

static Option<string?> LogOption() => new("--log")
{
    Description = "Файл лога (по умолчанию лог идёт в stderr).",
};

static Option<LogLevel> LogLevelOption() => new("--log-level")
{
    Description = "Минимальный уровень лога: Trace, Debug, Information, Warning, Error.",
    DefaultValueFactory = _ => LogLevel.Information,
};
