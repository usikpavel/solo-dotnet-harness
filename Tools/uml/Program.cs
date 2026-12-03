using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Tools.Common.Logging;
using Tools.Common.Text;
using Uml.Common;
using Uml.Features.Diagrams;
using Uml.Features.Distribution;

ConsoleOutput.Utf8();

var logPath = Argument("--log", args);
var logLevel = Argument("--log-level", args);

var toolDirectory = ToolPaths.ToolDirectory();

var services = new ServiceCollection();
services.AddLogging(builder =>
{
    builder.AddSimpleConsole(options => options.SingleLine = true);
    if (logPath is not null)
        builder.AddProvider(new FileLoggerProvider(logPath));
    builder.SetMinimumLevel(ParseLogLevel(logLevel));
});
services.AddSingleton(PlantUmlRelease.Read(Path.Combine(toolDirectory, "plantuml.version")));
services.AddSingleton<PlantUmlInstaller>();
services.AddSingleton<PlantUmlProcess>();
services.AddSingleton<DiagramFileCollector>();

using var provider = services.BuildServiceProvider();
var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("uml");
var root = BuildRoot(provider, toolDirectory, logger);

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

static RootCommand BuildRoot(IServiceProvider services, string toolDirectory, ILogger logger)
{
    var configPath = Path.Combine(toolDirectory, "plantuml.config");

    var ensure = new Command("ensure", "Скачать закреплённую native-сборку PlantUML и проверить SHA-256.");
    AddLoggingOptions(ensure);
    ensure.SetAction(async (_, cancellationToken) =>
    {
        var installer = services.GetRequiredService<PlantUmlInstaller>();
        var executable = await installer.EnsureAsync(cancellationToken);
        logger.LogInformation(
            "OK: PlantUML {Version} — {Executable}",
            installer.Release.Version,
            executable);
        return 0;
    });

    var render = new Command("render", "Отрисовать схемы .puml в .svg (по умолчанию) или .png.");
    var renderPaths = new Argument<string[]>("path")
    {
        Description = "Файлы .puml или каталоги (можно несколько).",
        Arity = ArgumentArity.OneOrMore,
    };
    var outputDirectory = new Option<string?>("--output-dir")
    {
        Description = "Куда положить результат; по умолчанию — рядом с исходником.",
    };
    var format = new Option<string>("--format")
    {
        Description = "Формат результата: svg (по умолчанию) или png.",
        DefaultValueFactory = _ => "svg",
    };
    render.Arguments.Add(renderPaths);
    render.Options.Add(outputDirectory);
    render.Options.Add(format);
    AddLoggingOptions(render);
    render.SetAction(async (parseResult, cancellationToken) =>
    {
        var value = (parseResult.GetValue(format) ?? "svg").ToLowerInvariant();
        if (value is not ("svg" or "png"))
        {
            logger.LogError("Неизвестный формат: {Format} (ожидается svg или png).", value);
            return 1;
        }

        return await RenderCommand.RunAsync(
            parseResult.GetValue(renderPaths) ?? [],
            parseResult.GetValue(outputDirectory),
            value,
            configPath,
            services.GetRequiredService<DiagramFileCollector>(),
            services.GetRequiredService<PlantUmlInstaller>(),
            services.GetRequiredService<PlantUmlProcess>(),
            logger,
            cancellationToken);
    });

    var check = new Command("check", "Проверить синтаксис схем .puml без отрисовки.");
    var checkPaths = new Argument<string[]>("path")
    {
        Description = "Файлы .puml или каталоги (можно несколько).",
        Arity = ArgumentArity.OneOrMore,
    };
    check.Arguments.Add(checkPaths);
    AddLoggingOptions(check);
    check.SetAction(async (parseResult, cancellationToken) => await CheckCommand.RunAsync(
        parseResult.GetValue(checkPaths) ?? [],
        configPath,
        services.GetRequiredService<DiagramFileCollector>(),
        services.GetRequiredService<PlantUmlInstaller>(),
        services.GetRequiredService<PlantUmlProcess>(),
        logger,
        cancellationToken));

    var rootCommand = new RootCommand("uml — схемы PlantUML: установка, рендер, проверка синтаксиса");
    rootCommand.Subcommands.Add(ensure);
    rootCommand.Subcommands.Add(render);
    rootCommand.Subcommands.Add(check);
    AddLoggingOptions(rootCommand);
    return rootCommand;
}

static void AddLoggingOptions(Command command)
{
    command.Options.Add(new Option<string?>("--log")
    {
        Description = "Писать лог в файл (UTF-8).",
    });
    command.Options.Add(new Option<string?>("--log-level")
    {
        Description = "Уровень лога: Trace, Debug, Information, Warning, Error.",
    });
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
