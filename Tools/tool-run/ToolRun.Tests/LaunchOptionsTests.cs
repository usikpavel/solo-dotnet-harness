using TUnit.Assertions;
using TUnit.Core;
using ToolRun.Services;

namespace ToolRun.Tests;

public sealed class LaunchOptionsTests
{
  [Test]
  public async Task Passes_Tool_Arguments_After_Separator()
  {
    var options = LaunchOptions.Parse(["C:\\tools\\demo", "--check", "--", "--limit", "3", "--json"]);

    await Assert.That(options.Check).IsTrue();
    await Assert.That(options.ToolArguments.Count).IsEqualTo(3);
    await Assert.That(options.ToolArguments[0]).IsEqualTo("--limit");
    await Assert.That(options.ToolArguments[2]).IsEqualTo("--json");
  }

  [Test]
  public async Task Rejects_Unknown_Launcher_Option()
  {
    var exception = Catch(() => LaunchOptions.Parse(["C:\\tools\\demo", "--limit", "3"]));

    await Assert.That(exception).IsNotNull();
    await Assert.That(exception!.Message).Contains("после --");
  }

  [Test]
  public async Task Requires_Tool_Directory()
  {
    var exception = Catch(() => LaunchOptions.Parse([]));

    await Assert.That(exception).IsNotNull();
  }

  [Test]
  public async Task Keeps_Tool_Argument_As_Is()
  {
    var options = LaunchOptions.Parse(["relative-tool"]);

    await Assert.That(options.Tool).IsEqualTo("relative-tool");
  }

  static ArgumentException? Catch(Func<LaunchOptions> action)
  {
    try
    {
      action();
      return null;
    }
    catch (ArgumentException exception)
    {
      return exception;
    }
  }
}
