using System.CommandLine;
using Tools.Common.Repo;
using Issues.Features.Counter;
using Issues.Features.Index;
using Issues.Features.Locate;
using Issues.Features.Mcp;
using Issues.Features.Move;
using Issues.Features.Resume;
using Issues.Features.Review;
using Issues.Features.Status;
using Issues.Features.Ui;
using Tools.Common.Text;

ConsoleOutput.Utf8();

var root = new RootCommand("issues — единый инструмент работы с задачами Issues");
root.Subcommands.Add(BuildCounterCommand());
root.Subcommands.Add(BuildStatusCommand());
root.Subcommands.Add(BuildFindCommand());
root.Subcommands.Add(BuildShowCommand());
root.Subcommands.Add(BuildResumeCommand());
root.Subcommands.Add(BuildMoveCommand());
root.Subcommands.Add(BuildReviewCommand());
root.Subcommands.Add(BuildIndexCommand());
root.Subcommands.Add(BuildMcpCommand());
root.Subcommands.Add(BuildUiCommand());
root.SetAction(_ => CounterCommands.Get(RepoRootPath(null)));

var invocation = new InvocationConfiguration { EnableDefaultExceptionHandler = false };
try
{
    return await root.Parse(args).InvokeAsync(invocation, CancellationToken.None);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"issues: {ex.Message}");
    return 1;
}

static string RepoRootPath(string? repo)
    => RepoLocator.Resolve(repo, AppContext.BaseDirectory) ?? throw new InvalidOperationException(
        "не найден корень репозитория (AGENTS.md) — укажите --repo");

static Option<string?> RepoOption()
    => new("--repo") { Description = "Корень репозитория (по умолчанию — вверх от каталога exe до AGENTS.md)." };

static Command BuildCounterCommand()
{
    var counter = new Command("counter", "Счётчик номеров задач Issues/COUNTER.md.");

    var get = new Command("get", "Счётчик основного дерева и номер следующей задачи (то же — без команды).");
    var getRepo = RepoOption();
    get.Options.Add(getRepo);
    get.SetAction(parse => CounterCommands.Get(RepoRootPath(parse.GetValue(getRepo))));

    var reserve = new Command(
        "reserve",
        "Выдать номер новой задачи: максимум по всем деревьям + 1, запись и коммит COUNTER.md в dev.");
    var reserveRepo = RepoOption();
    reserve.Options.Add(reserveRepo);
    reserve.SetAction(parse => CounterCommands.Reserve(RepoRootPath(parse.GetValue(reserveRepo))));

    var set = new Command("set", "Записать номер вручную — только основное дерево на dev (восстановление счётчика).");
    var numberArgument = new Argument<int>("number") { Description = "Последний использованный номер задачи." };
    var setRepo = RepoOption();
    set.Arguments.Add(numberArgument);
    set.Options.Add(setRepo);
    set.SetAction(parse => CounterCommands.Set(
        RepoRootPath(parse.GetValue(setRepo)),
        parse.GetValue(numberArgument)));

    var sync = new Command("sync", "Поднять счётчик до максимума номеров по всем деревьям (основное дерево, коммит).");
    var syncRepo = RepoOption();
    sync.Options.Add(syncRepo);
    sync.SetAction(parse => CounterCommands.Sync(RepoRootPath(parse.GetValue(syncRepo))));

    counter.Subcommands.Add(get);
    counter.Subcommands.Add(reserve);
    counter.Subcommands.Add(set);
    counter.Subcommands.Add(sync);
    counter.SetAction(_ => CounterCommands.Get(RepoRootPath(null)));
    return counter;
}

static Command BuildStatusCommand()
{
    var repoOption = new Option<string?>("--repo")
    {
        Description = "Корень репозитория (по умолчанию — вверх от каталога exe до AGENTS.md).",
    };
    var baseOption = new Option<string>("--base", "-b", "-Base")
    {
        Description = "Ветка, относительно которой считается «влито» (по умолчанию dev).",
        DefaultValueFactory = _ => "dev",
    };

    var jsonOption = new Option<bool>("--json") { Description = "Машинный отчёт (очереди, коммиты, счётчик)." };
    var strictOption = new Option<bool>("--strict")
    {
        Description = "Код 1, если файл с [готово к ревью] ещё в In Progress.",
    };

    var status = new Command("status", "Состояние очередей Issues по git-истории.");
    status.Options.Add(repoOption);
    status.Options.Add(baseOption);
    status.Options.Add(jsonOption);
    status.Options.Add(strictOption);
    status.SetAction(parse =>
    {
        var repoRoot = RepoRootPath(parse.GetValue(repoOption));
        var baseBranch = parse.GetValue(baseOption) ?? "dev";
        var issuesDir = Path.Combine(repoRoot, "Issues");

        var git = new GitClient(repoRoot).Read(baseBranch);
        var inProgressFiles = IssueScanner.Scan(issuesDir, "In Progress", git);
        var inProgress = IssueGrouper.Group(inProgressFiles);
        var reviewFiles = IssueScanner.Scan(issuesDir, "Review", git);
        var review = IssueGrouper.Group(reviewFiles);
        var counter = new CounterFile(Path.Combine(issuesDir, "COUNTER.md")).ReadOrZero();
        var maxIssue = IssueScanner.FindMaxIssueNumber(issuesDir);
        var strict = parse.GetValue(strictOption);
        var strictFailures = StatusReport.StrictFailures(inProgressFiles);
        var missingSlices = strict
            ? PlanSlices.Missing(issuesDir, "In Progress")
            : [];

        if (parse.GetValue(jsonOption))
        {
            Console.WriteLine(StatusJson.Serialize(StatusDto.From(
                baseBranch, git.CurrentBranch, inProgress, review, counter, maxIssue)));
            return strict && (strictFailures.Count > 0 || missingSlices.Count > 0) ? 1 : 0;
        }

        if (strict)
        {
            if (strictFailures.Count == 0 && missingSlices.Count == 0)
            {
                Console.WriteLine("strict: ok");
                return 0;
            }

            if (strictFailures.Count > 0)
            {
                Console.Write(StatusReport.BuildStrictFailures(strictFailures));
            }

            if (missingSlices.Count > 0)
            {
                Console.Write(StatusReport.BuildMissingSlices(missingSlices));
            }

            return 1;
        }

        Console.Write(StatusReport.Build(baseBranch, git.CurrentBranch, inProgress, reviewFiles, review, counter, maxIssue));
        return 0;
    });

    return status;
}

static Command BuildFindCommand()
{
    var repoOption = new Option<string?>("--repo")
    {
        Description = "Корень репозитория (по умолчанию — вверх от каталога exe до AGENTS.md).",
    };
    var queueOption = new Option<string?>("--queue")
    {
        Description = "Очередь Issues (например, \"In Progress\"); по умолчанию — все очереди.",
    };
    var treeOption = new Option<string?>("--tree")
    {
        Description = "Дерево: default или имя каталога worktree — уточняет копию файла.",
    };
    var jsonOption = new Option<bool>("--json") { Description = "Вывести JSON." };
    var categoryOption = new Option<string?>("--category")
    {
        Description = "Категория: Bug, Feat, Refactor, Arch, Infra, Docs, Test, Research, Report, Other. "
            + "Без номера — список файлов категории.",
    };
    var idArgument = new Argument<string?>("number")
    {
        Description = "Номер задачи или подзадачи: 36, 036, 112.3.1; без номера — список по --category.",
        Arity = ArgumentArity.ZeroOrOne,
    };

    var find = new Command("find", "Найти файл задачи по номеру во всех деревьях Issues/**.");
    find.Arguments.Add(idArgument);
    find.Options.Add(repoOption);
    find.Options.Add(queueOption);
    find.Options.Add(treeOption);
    find.Options.Add(jsonOption);
    find.Options.Add(categoryOption);
    find.SetAction(parse => IssueQueryCommands.Find(
        RepoRootPath(parse.GetValue(repoOption)),
        parse.GetValue(idArgument) ?? "",
        parse.GetValue(queueOption),
        parse.GetValue(treeOption),
        parse.GetValue(jsonOption),
        parse.GetValue(categoryOption)));
    return find;
}

static Command BuildShowCommand()
{
    var repoOption = new Option<string?>("--repo")
    {
        Description = "Корень репозитория (по умолчанию — вверх от каталога exe до AGENTS.md).",
    };
    var queueOption = new Option<string?>("--queue")
    {
        Description = "Очередь Issues (например, \"In Progress\"); по умолчанию — все очереди.",
    };
    var treeOption = new Option<string?>("--tree")
    {
        Description = "Дерево: default или имя каталога worktree — выбирает копию файла.",
    };
    var pathOnlyOption = new Option<bool>("--path-only")
    {
        Description = "Печатать только абсолютный путь, без содержимого.",
    };
    var hashOption = new Option<bool>("--hash") { Description = "Путь, дерево, очередь и sha256 — без содержимого." };
    var jsonOption = new Option<bool>("--json") { Description = "Вывести JSON (путь и содержимое)." };
    var categoryOption = new Option<string?>("--category")
    {
        Description = "Категория: Bug, Feat, Refactor, Arch, Infra, Docs, Test, Research, Report, Other — уточняет поиск.",
    };
    var idArgument = new Argument<string>("number")
    {
        Description = "Номер задачи или подзадачи: 36, 036, 112.3.1.",
    };

    var show = new Command("show", "Прочитать задачу или подзадачу по номеру (UTF-8).");
    show.Arguments.Add(idArgument);
    show.Options.Add(repoOption);
    show.Options.Add(queueOption);
    show.Options.Add(treeOption);
    show.Options.Add(pathOnlyOption);
    show.Options.Add(hashOption);
    show.Options.Add(jsonOption);
    show.Options.Add(categoryOption);
    show.SetAction(parse => IssueQueryCommands.Show(
        RepoRootPath(parse.GetValue(repoOption)),
        parse.GetValue(idArgument) ?? "",
        parse.GetValue(queueOption),
        parse.GetValue(treeOption),
        parse.GetValue(pathOnlyOption),
        parse.GetValue(jsonOption),
        parse.GetValue(categoryOption),
        parse.GetValue(hashOption)));
    return show;
}
static Command BuildResumeCommand()
{
    var repoOption = RepoOption();
    var jsonOption = new Option<bool>("--json") { Description = "Машинный паспорт: поля R8, разбирается ConvertFrom-Json." };
    var fullOption = new Option<bool>("--full")
    {
        Description = "Все коммиты задачи и git diff --stat от merge-base с dev.",
    };
    var idArgument = new Argument<string>("number")
    {
        Description = "Номер задачи или подзадачи: 191, 112.3.",
    };

    var resume = new Command(
        "resume",
        "Паспорт задачи: где лежит, ветка, ahead/behind, коммиты и правки — без текста задачи.");
    resume.Arguments.Add(idArgument);
    resume.Options.Add(repoOption);
    resume.Options.Add(jsonOption);
    resume.Options.Add(fullOption);
    resume.SetAction(parse => ResumeCommands.Print(
        RepoRootPath(parse.GetValue(repoOption)),
        parse.GetValue(idArgument) ?? "",
        parse.GetValue(jsonOption),
        parse.GetValue(fullOption)));
    return resume;
}

static Command BuildMoveCommand()
{
    var repoOption = RepoOption();
    var treeOption = new Option<string?>("--tree")
    {
        Description = "Дерево: default или имя каталога worktree (обязателен — мутация без дерева не выполняется).",
    };
    var toOption = new Option<string?>("--to")
    {
        Description = "Целевая очередь: Backlog, In Progress, Review, Done и т. п.",
    };
    var hashOption = new Option<string?>("--expected-hash", "--hash")
    {
        Description = "Хеш файла, который вы видели (sha256 из `show --hash`); для чистого файла не нужен.",
    };
    var noCommitOption = new Option<bool>("--no-commit")
    {
        Description = "Не коммитить: перемещение остаётся в индексе.",
    };
    var forceOption = new Option<bool>("--force")
    {
        Description = "Перенести изменённый файл без проверки хеша (версия подтверждена вручную).",
    };
    var idArgument = new Argument<string>("number")
    {
        Description = "Номер задачи или подзадачи: 189, 112.3.",
    };

    var move = new Command("move", "Перенести файл задачи в другую очередь одного дерева (git mv + коммит).");
    move.Arguments.Add(idArgument);
    move.Options.Add(repoOption);
    move.Options.Add(treeOption);
    move.Options.Add(toOption);
    move.Options.Add(hashOption);
    move.Options.Add(noCommitOption);
    move.Options.Add(forceOption);
    move.SetAction(parse => MoveCommands.Run(
        RepoRootPath(parse.GetValue(repoOption)),
        parse.GetValue(idArgument) ?? "",
        parse.GetValue(treeOption),
        parse.GetValue(toOption),
        parse.GetValue(hashOption),
        parse.GetValue(noCommitOption),
        parse.GetValue(forceOption)));
    return move;
}

static Command BuildReviewCommand()
{
    var repoOption = RepoOption();
    var treeOption = new Option<string?>("--tree")
    {
        Description = "Дерево задачи: default или имя каталога worktree (обязателен).",
    };
    var noteOption = new Option<string?>("--note")
    {
        Description = "Короткая строка после маркера: что сделано.",
    };
    var idArgument = new Argument<string>("number")
    {
        Description = "Номер задачи или подзадачи: 211, 112.3.",
    };

    var review = new Command(
        "review",
        "Сдать задачу: маркер в «Состоянии работ», перенос в Review, коммиты и проверка strict.");
    review.Arguments.Add(idArgument);
    review.Options.Add(repoOption);
    review.Options.Add(treeOption);
    review.Options.Add(noteOption);
    review.SetAction(parse => ReviewCommands.Run(
        RepoRootPath(parse.GetValue(repoOption)),
        parse.GetValue(idArgument) ?? "",
        parse.GetValue(treeOption),
        parse.GetValue(noteOption)));
    return review;
}

static Command BuildIndexCommand()
{
    var repoOption = new Option<string?>("--repo")
    {
        Description = "Корень репозитория (по умолчанию — вверх от каталога exe до AGENTS.md).",
    };
    var jsonOption = new Option<bool>("--json") { Description = "Вывести JSON (то же, что видят UI и MCP)." };

    var index = new Command("index", "Индекс задач по всем рабочим деревьям.");
    index.Options.Add(repoOption);
    index.Options.Add(jsonOption);
    index.SetAction(parse => IndexCommands.Print(
        RepoRootPath(parse.GetValue(repoOption)),
        parse.GetValue(jsonOption)));
    return index;
}

static Command BuildMcpCommand()
{
    var repoOption = new Option<string?>("--repo")
    {
        Description = "Корень репозитория (по умолчанию — вверх от каталога exe до AGENTS.md).",
    };

    var mcp = new Command("mcp", "MCP-сервер (stdio): задачи из всех рабочих деревьев.");
    mcp.Options.Add(repoOption);
    mcp.SetAction(parse => McpCommands
        .RunAsync(RepoRootPath(parse.GetValue(repoOption)))
        .GetAwaiter()
        .GetResult());
    return mcp;
}

static Command BuildUiCommand()
{
    var repoOption = RepoOption();
    var portOption = new Option<int>("--port")
    {
        Description = $"Порт на 127.0.0.1 (по умолчанию {UiHost.DefaultPort}).",
        DefaultValueFactory = _ => UiHost.DefaultPort,
    };
    var noBrowserOption = new Option<bool>("--no-browser")
    {
        Description = "Не открывать браузер.",
    };

    var ui = new Command("ui", "Просмотрщик задач: дерево, markdown, открытие в редакторе (только чтение).");
    ui.Options.Add(repoOption);
    ui.Options.Add(portOption);
    ui.Options.Add(noBrowserOption);
    ui.SetAction(parse => UiCommands
        .RunAsync(
            RepoRootPath(parse.GetValue(repoOption)),
            parse.GetValue(portOption),
            parse.GetValue(noBrowserOption))
        .GetAwaiter()
        .GetResult());
    return ui;
}
