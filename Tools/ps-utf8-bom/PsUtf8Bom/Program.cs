using System.CommandLine;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PsUtf8Bom.Cli;
using Tools.Common.Logging;
using PsUtf8Bom.Features.Conversion;
using PsUtf8Bom.Features.Conversion.Cli;
using Tools.Common.Text;

const string CommandName = "ps-utf8-bom";

    ConsoleOutput.Utf8();

var logPath = Argument("--log", args);
var logLevel = Argument("--log-level", args);

// `ps-utf8-bom Tools\ps-utf8-bom`: имя файла в первом токене совпадает с именем команды,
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
services.AddSingleton<BomConverter>();

using var provider = services.BuildServiceProvider();
var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("ps-utf8-bom");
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
    var pathArgument = new Argument<string?>("path")
    {
        Description = "Файл или каталог.",
        Arity = ArgumentArity.ZeroOrOne,
    };
    var checkOption = new Option<bool>("--check", "-Check")
    {
        Description = "Только проверить: ничего не писать; код 1, если есть файлы, требующие конвертации.",
    };
    var recurseOption = new Option<bool>("--recurse", "-Recurse")
    {
        Description = "Обойти подкаталоги.",
    };
    var filterOption = new Option<string>("--filter", "-Filter")
    {
        Description = "Шаблон имён для режима каталога.",
        DefaultValueFactory = _ => "*.ps1",
    };
    var logOption = new Option<string?>("--log")
    {
        Description = "Писать лог в файл (UTF-8). Обрабатывается при старте, здесь — чтобы разбор аргументов его принимал.",
    };
    var logLevelOption = new Option<string?>("--log-level")
    {
        Description = "Уровень лога: Trace, Debug, Information, Warning, Error.",
    };

    var root = new RootCommand("ps-utf8-bom — перевод файлов в UTF-8 с BOM");
    root.Arguments.Add(pathArgument);
    root.Options.Add(checkOption);
    root.Options.Add(recurseOption);
    root.Options.Add(filterOption);
    root.Options.Add(logOption);
    root.Options.Add(logLevelOption);
    root.SetAction(parse =>
    {
        var path = parse.GetValue(pathArgument) ?? pathTakenAsCommand;
        if (string.IsNullOrEmpty(path))
        {
            logger.LogError("Не указан путь: нужен файл или каталог (см. --help).");
            return 1;
        }

        var request = new ConversionRequest(
            path,
            parse.GetValue(filterOption) ?? "*.ps1",
            parse.GetValue(recurseOption),
            parse.GetValue(checkOption));
        return ConvertCommand.Run(request, services.GetRequiredService<BomConverter>(), logger);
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
