using System.CommandLine;
using Check.Features.Run;
using Microsoft.Extensions.Logging;
using Tools.Common.Logging;
using Tools.Common.Repo;
using Tools.Common.Text;

ConsoleOutput.Utf8();

var logPath = Argument("--log", args);
var logLevel = ParseLogLevel(Argument("--log-level", args));

using var loggerFactory = LoggerFactory.Create(builder =>
{
    builder.AddSimpleConsole(options => options.SingleLine = true);
    builder.SetMinimumLevel(LogLevel.Warning);
    if (logPath is not null)
    {
        builder.AddProvider(new FileLoggerProvider(logPath, logLevel));
        builder.AddFilter<FileLoggerProvider>((_, level) => level >= logLevel);
    }
});
var logger = loggerFactory.CreateLogger("check");

var repoOption = new Option<string?>("--repo")
{
    Description = "Корень репозитория (по умолчанию — вверх от каталога exe до AGENTS.md).",
};
var baseOption = new Option<string?>("--base", "-b")
{
    Description = "База для --changed и review (по умолчанию — baseBranch из harness.json, иначе dev).",
};
var changedOption = new Option<bool>("--changed")
{
    Description = "Проверять переводы строк только в изменённых файлах относительно базы.",
};
var toolsOption = new Option<bool>("--tools")
{
    Description = "Собрать все инструменты Tools/ и прогнать их тесты (остальные проверки не выполняются).",
};

var logOption = new Option<string?>("--log")
{
    Description = "Писать шаги проверок в лог (UTF-8).",
};
var logLevelOption = new Option<string?>("--log-level")
{
    Description = "Уровень лога: Trace, Debug, Information, Warning, Error.",
};

var root = new RootCommand("check — проверки правил репозитория одной командой");
root.Options.Add(repoOption);
root.Options.Add(baseOption);
root.Options.Add(changedOption);
root.Options.Add(toolsOption);
root.Options.Add(logOption);
root.Options.Add(logLevelOption);
root.SetAction(parse => RunAsync(
    parse.GetValue(repoOption),
    parse.GetValue(baseOption),
    parse.GetValue(changedOption),
    parse.GetValue(toolsOption),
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

static async Task<int> RunAsync(string? repo, string? baseOptionValue, bool changed, bool tools, ILogger logger)
{
    var repoRoot = repo ?? RepoLocator.FindFromExe();
    if (repoRoot is null)
    {
        logger.LogError("Не найден корень репозитория (AGENTS.md). Укажите --repo.");
        return 1;
    }

    var baseBranch = BaseBranchResolver.Default;
    IReadOnlyList<CheckOutcome> outcomes;
    try
    {
        baseBranch = BaseBranchResolver.Resolve(repoRoot, baseOptionValue);
        outcomes = await CheckRunner.RunAsync(repoRoot, baseBranch, changed, tools, CancellationToken.None, logger);
    }
    catch (Exception exception) when (exception is IOException or InvalidOperationException)
    {
        logger.LogError(exception, "Проверка не выполнена.");
        return 1;
    }

    ConsoleOutput.Write(CheckPrinter.Render(repoRoot, baseBranch, outcomes));
    return CheckRunner.HasFailures(outcomes) ? 1 : 0;
}

static LogLevel ParseLogLevel(string? value)
    => Enum.TryParse<LogLevel>(value, ignoreCase: true, out var level) ? level : LogLevel.Information;

static string? Argument(string name, string[] arguments)
{
    for (var i = 0; i < arguments.Length; i++)
    {
        if (arguments[i] == name && i + 1 < arguments.Length)
            return arguments[i + 1];
        if (arguments[i].StartsWith(name + "=", StringComparison.Ordinal))
            return arguments[i][(name.Length + 1)..];
    }

    return null;
}
