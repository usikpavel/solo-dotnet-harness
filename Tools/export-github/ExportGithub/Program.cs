using System.CommandLine;
using ExportGithub.Features.Export;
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
var logger = loggerFactory.CreateLogger("export-github");

var repoOption = new Option<string?>("--repo")
{
    Description = "Корень репозитория (по умолчанию — вверх от каталога exe до AGENTS.md).",
};
var refOption = new Option<string>("--ref")
{
    Description = "Ref источника: ветка или тег.",
    DefaultValueFactory = _ => "main",
};
var outOption = new Option<string?>("--out")
{
    Description = "Каталог публичного экспорта; по умолчанию — \"<репозиторий> export-to-github\" рядом.",
};
var forceOption = new Option<bool>("--force")
{
    Description = "Перезаписать существующий каталог экспорта.",
};
var authorOption = new Option<string>("--author")
{
    Description = "Автор начального коммита: \"Имя <почта>\".",
    DefaultValueFactory = _ => "Solo .NET Harness <noreply@example.com>",
};
var stoplistOption = new Option<string?>("--stoplist")
{
    Description = "Личный стоп-лист (JSON). По умолчанию — Tools/export-github/stoplist.Local.json.",
};
var noCheckOption = new Option<bool>("--no-check")
{
    Description = "Не запускать Tools/check внутри экспорта (быстрая проверка структуры).",
};
var logOption = new Option<string?>("--log")
{
    Description = "Писать шаги экспорта в лог (UTF-8).",
};
var logLevelOption = new Option<string?>("--log-level")
{
    Description = "Уровень лога: Trace, Debug, Information, Warning, Error.",
};

var root = new RootCommand("export-github — чистый публичный экспорт репозитория");
root.Options.Add(repoOption);
root.Options.Add(refOption);
root.Options.Add(outOption);
root.Options.Add(forceOption);
root.Options.Add(authorOption);
root.Options.Add(stoplistOption);
root.Options.Add(noCheckOption);
root.Options.Add(logOption);
root.Options.Add(logLevelOption);
root.SetAction(parse => RunAsync(
    parse.GetValue(repoOption),
    parse.GetValue(refOption) ?? "main",
    parse.GetValue(outOption),
    parse.GetValue(forceOption),
    parse.GetValue(authorOption) ?? "Solo .NET Harness <noreply@example.com>",
    parse.GetValue(stoplistOption),
    !parse.GetValue(noCheckOption),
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
    string refName,
    string? outPath,
    bool force,
    string author,
    string? stoplist,
    bool runChecks,
    ILogger logger)
{
    var repoRoot = repo ?? RepoLocator.FindFromExe();
    if (repoRoot is null)
    {
        logger.LogError("Не найден корень репозитория (AGENTS.md). Укажите --repo.");
        return 1;
    }

    var toolRoot = Path.Combine(repoRoot, "Tools", "export-github");
    var options = new ExportOptions(
        repoRoot,
        refName,
        outPath ?? await ExportPaths.DefaultOutPathAsync(repoRoot, CancellationToken.None),
        force,
        author,
        Path.Combine(toolRoot, "manifest.json"),
        stoplist ?? Path.Combine(toolRoot, "stoplist.Local.json"),
        runChecks);

    try
    {
        var result = await new ExportService(logger).RunAsync(options, CancellationToken.None);
        ConsoleOutput.Write(ExportReport.Render(result));
        return result.Ok ? 0 : 1;
    }
    catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
    {
        logger.LogError(exception, "Экспорт не выполнен.");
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
