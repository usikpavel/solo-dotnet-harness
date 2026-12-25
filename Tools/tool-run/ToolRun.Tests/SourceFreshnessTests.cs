using TUnit.Assertions;
using TUnit.Core;
using ToolRun.Services;

namespace ToolRun.Tests;

public sealed class SourceFreshnessTests
{
  static readonly DateTime BaseTime = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

  [Test]
  public async Task Fresh_When_Executable_Is_Newer()
  {
    using var tool = new TempTool();
    tool.Write("App/App.csproj", TempTool.Project("demo"));
    tool.Write("App/Program.cs", "// code");
    var executable = tool.Write("App/bin/Release/net10.0/demo.exe", "");
    tool.Touch("App/App.csproj", BaseTime);
    tool.Touch("App/Program.cs", BaseTime);
    tool.Touch("App/bin/Release/net10.0/demo.exe", BaseTime.AddMinutes(1));

    var report = SourceFreshness.Check(ToolProjectLocator.Locate(tool.Root), executable);

    await Assert.That(report.Stale).IsFalse();
  }

  [Test]
  public async Task Stale_When_Source_Is_Newer()
  {
    using var tool = new TempTool();
    tool.Write("App/App.csproj", TempTool.Project("demo"));
    tool.Write("App/Program.cs", "// code");
    var executable = tool.Write("App/bin/Release/net10.0/demo.exe", "");
    tool.Touch("App/App.csproj", BaseTime);
    tool.Touch("App/Program.cs", BaseTime.AddMinutes(2));
    tool.Touch("App/bin/Release/net10.0/demo.exe", BaseTime);

    var report = SourceFreshness.Check(ToolProjectLocator.Locate(tool.Root), executable);

    await Assert.That(report.Stale).IsTrue();
    await Assert.That(report.NewestSource).Contains("Program.cs");
  }

  [Test]
  public async Task Stale_When_Referenced_Project_Changes()
  {
    using var tool = new TempTool();
    tool.Write("Lib/Lib.csproj", TempTool.Project("lib", outputType: null));
    tool.Write("Lib/Helper.cs", "// helper");
    tool.Write("App/App.csproj", TempTool.Project("demo", projectReference: @"..\Lib\Lib.csproj"));
    tool.Write("App/Program.cs", "// code");
    var executable = tool.Write("App/bin/Release/net10.0/demo.exe", "");
    tool.Touch("App/App.csproj", BaseTime);
    tool.Touch("Lib/Lib.csproj", BaseTime);
    tool.Touch("App/Program.cs", BaseTime);
    tool.Touch("App/bin/Release/net10.0/demo.exe", BaseTime.AddMinutes(1));
    tool.Touch("Lib/Helper.cs", BaseTime.AddMinutes(5));

    var report = SourceFreshness.Check(ToolProjectLocator.Locate(tool.Root), executable);

    await Assert.That(report.Stale).IsTrue();
    await Assert.That(report.NewestSource).Contains("Helper.cs");
  }

  [Test]
  public async Task Ignores_Files_In_Bin()
  {
    using var tool = new TempTool();
    tool.Write("App/App.csproj", TempTool.Project("demo"));
    tool.Write("App/Program.cs", "// code");
    var executable = tool.Write("App/bin/Release/net10.0/demo.exe", "");
    var junk = tool.Write("App/bin/Release/net10.0/junk.cs", "// generated");
    tool.Touch("App/App.csproj", BaseTime);
    tool.Touch("App/Program.cs", BaseTime);
    tool.Touch("App/bin/Release/net10.0/demo.exe", BaseTime.AddMinutes(1));
    tool.Touch("App/bin/Release/net10.0/junk.cs", BaseTime.AddHours(1));

    var report = SourceFreshness.Check(ToolProjectLocator.Locate(tool.Root), executable);

    await Assert.That(report.Stale).IsFalse();
    await Assert.That(junk).IsNotEmpty();
  }

  [Test]
  public async Task Stale_When_Static_File_Changes()
  {
    using var tool = new TempTool();
    tool.Write("App/App.csproj", TempTool.Project("demo"));
    tool.Write("App/Program.cs", "// code");
    tool.Write("App/wwwroot/app.js", "// ui");
    tool.Write("App/wwwroot/icon.svg", "<svg/>");
    var executable = tool.Write("App/bin/Release/net10.0/demo.exe", "");
    tool.Touch("App/App.csproj", BaseTime);
    tool.Touch("App/Program.cs", BaseTime);
    tool.Touch("App/wwwroot/app.js", BaseTime);
    tool.Touch("App/wwwroot/icon.svg", BaseTime.AddMinutes(5));
    tool.Touch("App/bin/Release/net10.0/demo.exe", BaseTime.AddMinutes(1));

    var report = SourceFreshness.Check(ToolProjectLocator.Locate(tool.Root), executable);

    await Assert.That(report.Stale).IsTrue();
    await Assert.That(report.NewestSource).Contains("icon.svg");
    await Assert.That(report.StaticSourceCount).IsEqualTo(2);
  }

  [Test]
  public async Task Counts_Static_By_Any_Extension_Under_Wwwroot()
  {
    using var tool = new TempTool();
    tool.Write("App/App.csproj", TempTool.Project("demo"));
    tool.Write("App/Program.cs", "// code");
    tool.Write("App/wwwroot/app.js", "// ui");
    tool.Write("App/wwwroot/sub/logo.png", "png");
    tool.Write("App/wwwroot/fonts/ui.woff2", "woff2");
    var executable = tool.Write("App/bin/Release/net10.0/demo.exe", "");
    tool.Touch("App/App.csproj", BaseTime);
    tool.Touch("App/Program.cs", BaseTime);
    tool.Touch("App/wwwroot/app.js", BaseTime);
    tool.Touch("App/wwwroot/sub/logo.png", BaseTime);
    tool.Touch("App/wwwroot/fonts/ui.woff2", BaseTime);
    tool.Touch("App/bin/Release/net10.0/demo.exe", BaseTime.AddMinutes(1));

    var report = SourceFreshness.Check(ToolProjectLocator.Locate(tool.Root), executable);

    await Assert.That(report.Stale).IsFalse();
    await Assert.That(report.StaticSourceCount).IsEqualTo(3);
  }

  [Test]
  public async Task Stale_When_Output_Has_Fresh_Service_Files_But_Old_Executable()
  {
    using var tool = new TempTool();
    tool.Write("App/App.csproj", TempTool.Project("demo"));
    tool.Write("App/Program.cs", "// code");
    var executable = tool.Write("App/bin/Release/net10.0/demo.exe", "");
    var service = tool.Write("App/bin/Release/net10.0/demo.deps.json", "{}");
    tool.Touch("App/App.csproj", BaseTime);
    tool.Touch("App/Program.cs", BaseTime.AddMinutes(2));
    tool.Touch("App/bin/Release/net10.0/demo.exe", BaseTime);
    // Частично упавшая сборка обновила служебный файл вывода, а exe остался старым (задача 201).
    tool.Touch("App/bin/Release/net10.0/demo.deps.json", BaseTime.AddMinutes(5));

    var report = SourceFreshness.Check(ToolProjectLocator.Locate(tool.Root), executable);

    await Assert.That(report.Stale).IsTrue();
    await Assert.That(service).IsNotEmpty();
  }

  [Test]
  public async Task Fresh_When_Static_Copy_Is_Newer_Than_Executable()
  {
    using var tool = new TempTool();
    tool.Write("App/App.csproj", TempTool.Project("demo"));
    tool.Write("App/Program.cs", "// code");
    tool.Write("App/wwwroot/app.js", "// ui");
    var executable = tool.Write("App/bin/Release/net10.0/demo.exe", "");
    var copied = tool.Write("App/bin/Release/net10.0/wwwroot/app.js", "// ui");
    tool.Touch("App/App.csproj", BaseTime);
    tool.Touch("App/Program.cs", BaseTime);
    tool.Touch("App/wwwroot/app.js", BaseTime.AddMinutes(3));
    tool.Touch("App/bin/Release/net10.0/demo.exe", BaseTime.AddMinutes(1));
    // Статика скопирована в вывод с mtime исходника, exe при этом не перелинковывался (задача 196).
    tool.Touch("App/bin/Release/net10.0/wwwroot/app.js", BaseTime.AddMinutes(3));

    var report = SourceFreshness.Check(ToolProjectLocator.Locate(tool.Root), executable);

    await Assert.That(report.Stale).IsFalse();
    await Assert.That(copied).IsNotEmpty();
  }
}
