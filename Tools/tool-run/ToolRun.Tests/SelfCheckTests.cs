using TUnit.Assertions;
using TUnit.Core;
using ToolRun.Services;

namespace ToolRun.Tests;

public sealed class SelfCheckTests
{
  static readonly DateTime BaseTime = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
  const string Bin = "App/bin/Release/net10.0/";

  [Test]
  public async Task Recognizes_Both_Forms()
  {
    await Assert.That(SelfCheck.IsSelfCheck(["self-check"])).IsTrue();
    await Assert.That(SelfCheck.IsSelfCheck(["--self-check"])).IsTrue();
    await Assert.That(SelfCheck.IsSelfCheck([Bin])).IsFalse();
    await Assert.That(SelfCheck.IsSelfCheck([])).IsFalse();
  }

  [Test]
  public async Task Rejects_Arguments_After_Self_Check()
  {
    using var tool = new TempTool();
    tool.Write("App/App.csproj", TempTool.Project("demo"));

    var exception = Catch(() => SelfCheck.Run(["self-check", "--", "status"], tool.Root));

    await Assert.That(exception).IsNotNull();
    await Assert.That(exception!.Message).Contains("не принимает аргументов");
  }

  [Test]
  public async Task Fresh_When_Executable_Is_Newer()
  {
    using var tool = TempTool.WithBuiltExe(BaseTime, BaseTime.AddMinutes(1));

    var report = SelfCheck.Run(["--self-check"], tool.BinDirectory);

    await Assert.That(report.Fresh).IsTrue();
    await Assert.That(report.Line).Contains("fresh=true");
    await Assert.That(report.Line).Contains("exe-time=2026-01-01T12:01:00");
  }

  [Test]
  public async Task Stale_When_Source_Is_Newer()
  {
    using var tool = TempTool.WithBuiltExe(BaseTime, BaseTime.AddMinutes(-1));

    var report = SelfCheck.Run(["self-check"], tool.BinDirectory);

    await Assert.That(report.Fresh).IsFalse();
    await Assert.That(report.Line).Contains("fresh=false");
    await Assert.That(report.Line).Contains("Program.cs");
  }

  [Test]
  public async Task Reports_Missing_Executable()
  {
    using var tool = new TempTool();
    tool.Write("App/App.csproj", TempTool.Project("demo"));
    tool.Write("App/Program.cs", "// code");
    tool.Touch("App/App.csproj", BaseTime);
    tool.Touch("App/Program.cs", BaseTime.AddMinutes(3));

    var report = SelfCheck.Run(["self-check"], tool.BinDirectory);

    await Assert.That(report.Fresh).IsFalse();
    await Assert.That(report.Executable).IsNull();
    await Assert.That(report.Line).Contains("exe=(нет)");
    await Assert.That(report.Line).Contains("newest-time=2026-01-01T12:03:00");
  }

  [Test]
  public async Task Formats_One_Line_With_Keys_In_Order()
  {
    using var tool = TempTool.WithBuiltExe(BaseTime, BaseTime.AddMinutes(1));

    var line = SelfCheck.Run(["self-check"], tool.BinDirectory).Line;

    var keys = new[] { "self: ", "exe=", "exe-time=", "newest-source=", "newest-time=", "fresh=" };
    var indexes = keys.Select(key => line.IndexOf(key, StringComparison.Ordinal)).ToList();
    await Assert.That(indexes.All(index => index >= 0)).IsTrue();
    await Assert.That(indexes.SequenceEqual(indexes.Order())).IsTrue();
    await Assert.That(line.Contains('\n')).IsFalse();
  }

  static Exception? Catch(Action action)
  {
    try
    {
      action();
      return null;
    }
    catch (Exception exception)
    {
      return exception;
    }
  }
}
