using System.CommandLine;
using DotnetBuild.Common;
using DotnetBuild.Features.All;
using DotnetBuild.Features.Build;
using DotnetBuild.Features.Tests;
using Tools.Common.Text;

ConsoleOutput.Utf8();

// Окружение агента (Comate) выставляет PLATFORM=saas: MSBuild читает переменные окружения как глобальные
// свойства и падает на конфигурации "Debug|saas", а вывод уводит в bin\saas\Debug.
Environment.SetEnvironmentVariable("PLATFORM", null);

try
{
    var invocation = new InvocationConfiguration { EnableDefaultExceptionHandler = false };
    return await BuildRoot().Parse(args).InvokeAsync(invocation, CancellationToken.None);
}
catch (Exception exception)
{
    Console.WriteLine($"error: {exception.GetType().Name}: {exception.Message}");
    return 1;
}

static RootCommand BuildRoot()
{
    var paths = RepoPaths.Resolve();

    var root = new RootCommand("dotnet-build — сборка и тесты решения «Source Code»");
    root.Subcommands.Add(BuildCommand.Create(paths));
    root.Subcommands.Add(TestCommand.Create(paths));
    root.Subcommands.Add(AllCommand.Create(paths));
    return root;
}
