using System.CommandLine;
using Md.Cli;
using Tools.Common.Logging;
using Md.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Tools.Common.Text;

ConsoleOutput.Utf8();

var logPath = Argument("--log", args);
var services = new ServiceCollection();
services.AddLogging(builder =>
{
  builder.AddSimpleConsole(options => options.SingleLine = true);
  if (logPath is not null)
    builder.AddProvider(new FileLoggerProvider(logPath));
  builder.SetMinimumLevel(LogLevel.Information);
});
services.AddSingleton<MarkdownTools>();

using var provider = services.BuildServiceProvider();
var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("md");

try
{
  var invocation = new InvocationConfiguration { EnableDefaultExceptionHandler = false };
  return await Root.Build(provider).Parse(args).InvokeAsync(invocation, CancellationToken.None);
}
catch (Exception exception)
{
  logger.LogError(exception, "Сбой.");
  return 1;
}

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
