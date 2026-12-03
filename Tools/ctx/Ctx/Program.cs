using System.CommandLine;
using Ctx.Features.Context.Cli;
using Microsoft.Extensions.Logging;
using Tools.Common.Repo;
using Tools.Common.Text;

ConsoleOutput.Utf8();

using var loggerFactory = LoggerFactory.Create(builder => builder
    .AddSimpleConsole(options => options.SingleLine = true)
    .SetMinimumLevel(LogLevel.Information));
var logger = loggerFactory.CreateLogger("ctx");

var repoOption = new Option<string?>("--repo")
{
    Description = "Корень репозитория (по умолчанию — вверх от каталога exe до AGENTS.md).",
};
var budgetOption = new Option<long>("--budget")
{
    Description = "Бюджет ядра в байтах: AGENTS.md + .mdr + skills.",
    DefaultValueFactory = _ => 49152,
};
var bytesPerTokenOption = new Option<double>("--bytes-per-token")
{
    Description = "Коэффициент оценки токенов: байт на токен.",
    DefaultValueFactory = _ => 4.0,
};
var jsonOption = new Option<bool>("--json")
{
    Description = "Машинный формат отчёта.",
};
var checkOption = new Option<bool>("--check")
{
    Description = "Код 1, если ядро превышает бюджет.",
};
var maxDuplicatesOption = new Option<int>("--max-duplicates")
{
    Description = "Сколько примеров дублей строк показывать.",
    DefaultValueFactory = _ => 10,
};

var root = new RootCommand("ctx — замер постоянного контекста агента: правила, skills, память");
root.Options.Add(repoOption);
root.Options.Add(budgetOption);
root.Options.Add(bytesPerTokenOption);
root.Options.Add(jsonOption);
root.Options.Add(checkOption);
root.Options.Add(maxDuplicatesOption);
root.SetAction(parse => ReportCommand.Run(
    parse.GetValue(repoOption),
    parse.GetValue(budgetOption),
    parse.GetValue(bytesPerTokenOption),
    parse.GetValue(jsonOption),
    parse.GetValue(checkOption),
    parse.GetValue(maxDuplicatesOption),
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
