using System.CommandLine;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TextEol.Cli;
using Tools.Common.Logging;
using TextEol.Features.LineEndings;
using TextEol.Features.LineEndings.Cli;
using Tools.Common.Text;

const string CommandName = "text-eol";

    ConsoleOutput.Utf8();

var logPath = Argument("--log", args);
var logLevel = Argument("--log-level", args);

// `text-eol Tools\text-eol`: имя файла в первом токене совпадает с именем команды,
// System.CommandLine забирает его как имя команды — путь забираем сами.
var pathTakenAsCommand = CommandNameCollision.PathTakenAsCommandName(args, CommandName);
var invocationArgs = pathTakenAsCommand is null ? args : args[1..];

var services = new ServiceCollection();
services.AddLogging(builder =>
{
    builder.AddSimpleConsole(options => options.SingleLine = true);
    if (logPath is not null)
        builder.AddProvider(new FileLoggerProvider(logPath));
    builder.SetMinimumLevel(ParseLogLevel(logLevel));
});
services.AddSingleton<LineEndingNormalizer>();

using var provider = services.BuildServiceProvider();
var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("text-eol");
var root = BuildRoot(provider, logger, pathTakenAsCommand);

var invocation = new InvocationConfiguration { EnableDefaultExceptionHandler = false };
try
{
    return await root.Parse(invocationArgs).InvokeAsync(invocation, CancellationToken.None);
}
catch (Exception exception)
{
    logger.LogError(exception, "Сбой.");
    return 1;
}

static RootCommand BuildRoot(IServiceProvider services, ILogger logger, string? pathTakenAsCommand)
{
    var pathsArgument = new Argument<string[]>("path")
    {
        Description = "Файлы и каталоги (можно несколько).",
        Arity = ArgumentArity.ZeroOrMore,
    };
    var eolOption = new Option<string>("--eol", "-Eol")
    {
        Description = "Целевой перевод строк: crlf (по умолчанию) или lf.",
        DefaultValueFactory = _ => "crlf",
    };
    var listOption = new Option<bool>("--list", "-List")
    {
        Description = "Печатать путь каждого изменённого файла.",
    };
    var checkOption = new Option<bool>("--check")
    {
        Description = "Только проверить: код 1, если есть файлы с другим переводом строк.",
    };
    var logOption = new Option<string?>("--log")
    {
        Description = "Писать лог в файл (UTF-8). Обрабатывается при старте, здесь — чтобы разбор аргументов его принимал.",
    };
    var logLevelOption = new Option<string?>("--log-level")
    {
        Description = "Уровень лога: Trace, Debug, Information, Warning, Error.",
    };

    var root = new RootCommand("text-eol — приведение переводов строк к одному виду");
    root.Arguments.Add(pathsArgument);
    root.Options.Add(eolOption);
    root.Options.Add(listOption);
    root.Options.Add(checkOption);
    root.Options.Add(logOption);
    root.Options.Add(logLevelOption);
    root.SetAction(parse =>
    {
        // Токен, который System.CommandLine принял за имя команды, — тоже путь: ставим его первым.
        var paths = new List<string>(parse.GetValue(pathsArgument) ?? []);
        if (pathTakenAsCommand is not null)
            paths.Insert(0, pathTakenAsCommand);

        if (paths.Count == 0)
        {
            logger.LogError("Не указан путь: нужен файл или каталог (см. --help).");
            return 1;
        }

        var target = LineEndingKindExtensions.Parse(parse.GetValue(eolOption));
        return ConvertCommand.Run(
            paths,
            target,
            parse.GetValue(listOption),
            parse.GetValue(checkOption),
            services.GetRequiredService<LineEndingNormalizer>(),
            logger);
    });
    return root;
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
