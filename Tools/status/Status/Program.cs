using System.CommandLine;
using Microsoft.Extensions.Logging;
using Status.Features.Report;
using Tools.Common.Repo;
using Tools.Common.Text;

ConsoleOutput.Utf8();

using var loggerFactory = LoggerFactory.Create(builder => builder
    .AddSimpleConsole(options => options.SingleLine = true)
    .SetMinimumLevel(LogLevel.Warning));
var logger = loggerFactory.CreateLogger("status");

var repoOption = new Option<string?>("--repo")
{
    Description = "Корень репозитория (по умолчанию — вверх от каталога exe до AGENTS.md).",
};
var baseOption = new Option<string?>("--base", "-b")
{
    Description = "Ветка, относительно которой считается «влито» (по умолчанию — baseBranch из harness.json, иначе dev).",
};
var jsonOption = new Option<bool>("--json")
{
    Description = "Машинный отчёт: задачи, деревья, Serena, предупреждения.",
};

var numberArgument = new Argument<string?>("number")
{
    Description = "Номер задачи или подзадачи: 211, 211.2 — сводка по одной задаче.",
    Arity = ArgumentArity.ZeroOrOne,
};

var root = new RootCommand("status — состояние задач, рабочих деревьев и Serena одной командой");
root.Arguments.Add(numberArgument);
root.Options.Add(repoOption);
root.Options.Add(baseOption);
root.Options.Add(jsonOption);
root.SetAction(parse => RunAsync(
    parse.GetValue(repoOption),
    parse.GetValue(baseOption),
    parse.GetValue(numberArgument),
    parse.GetValue(jsonOption),
    logger));

var invocation = new InvocationConfiguration { EnableDefaultExceptionHandler = false };
try
{
    return await root.Parse(args).InvokeAsync(invocation, CancellationToken.None);
}
catch (Exception exception)
{
    logger.LogError(exception, "Сбой.");
    return 1;
}

static async Task<int> RunAsync(string? repo, string? baseOptionValue, string? number, bool json, ILogger logger)
{
    var repoRoot = RepoLocator.Resolve(repo, AppContext.BaseDirectory);
    if (repoRoot is null)
    {
        logger.LogError("Не найден корень репозитория (AGENTS.md). Укажите --repo.");
        return 1;
    }

    var baseBranch = BaseBranchResolver.Resolve(repoRoot, baseOptionValue);

    if (number is { Length: > 0 })
    {
        var task = await StatusCollector.CollectTaskAsync(
            repoRoot, baseBranch, number, logger, CancellationToken.None);
        if (task.Task is null)
            return 1;

        if (json)
            Console.WriteLine(ReportJson.SerializeTask(task.Task));
        else
            ConsoleOutput.Write(StatusPrinter.RenderTask(task.Task));

        return task.Failed ? 1 : 0;
    }

    var result = await StatusCollector.CollectAsync(repoRoot, baseBranch, logger, CancellationToken.None);
    if (result.Report is null)
        return 1;

    if (json)
        Console.WriteLine(ReportJson.Serialize(result.Report));
    else
        ConsoleOutput.Write(StatusPrinter.Render(result.Report));

    return result.Failed ? 1 : 0;
}
