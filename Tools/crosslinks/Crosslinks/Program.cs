using System.CommandLine;
using Crosslinks.Features.Check;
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
var logger = loggerFactory.CreateLogger("crosslinks");

var repoOption = new Option<string?>("--repo")
{
    Description = "Корень репозитория (по умолчанию — вверх от каталога exe до AGENTS.md).",
};
var registryOption = new Option<string?>("--registry")
{
    Description = "Реестр связей (по умолчанию — Tools/crosslinks/crosslinks.json).",
};
var clonesOption = new Option<string?>("--clones")
{
    Description = "Корень локальных клонов публичных репозиториев; сильнее appsettings.Local.json.",
};
var logOption = new Option<string?>("--log")
{
    Description = "Писать шаги проверки в лог (UTF-8).",
};
var logLevelOption = new Option<string?>("--log-level")
{
    Description = "Уровень лога: Trace, Debug, Information, Warning, Error.",
};

var root = new RootCommand("crosslinks — проверка кросс-ссылок между публичными репозиториями");
root.Options.Add(repoOption);
root.Options.Add(registryOption);
root.Options.Add(clonesOption);
root.Options.Add(logOption);
root.Options.Add(logLevelOption);
root.SetAction(parse => RunAsync(
    parse.GetValue(repoOption),
    parse.GetValue(registryOption),
    parse.GetValue(clonesOption),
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

static async Task<int> RunAsync(
    string? repo,
    string? registryPath,
    string? clones,
    ILogger logger)
{
    var repoRoot = repo ?? RepoLocator.FindFromExe();
    if (repoRoot is null)
    {
        logger.LogError("Не найден корень репозитория (AGENTS.md). Укажите --repo.");
        return 1;
    }

    var toolRoot = Path.Combine(repoRoot, "Tools", "crosslinks");
    try
    {
        var registry = CrosslinksRegistry.Load(registryPath ?? Path.Combine(toolRoot, "crosslinks.json"));
        var clonesRoot = clones ?? CrosslinksSettings.Load(Path.Combine(toolRoot, "appsettings.Local.json")).ClonesRoot;
        var result = await new CrosslinksChecker().CheckAsync(
            registry, repoRoot, clonesRoot, CancellationToken.None);
        ConsoleOutput.Write(CrosslinksReport.Render(result));
        return result.Ok ? 0 : 1;
    }
    catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
    {
        logger.LogError(exception, "Проверка не выполнена.");
        return 1;
    }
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
