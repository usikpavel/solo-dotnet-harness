using TUnit.Assertions;
using TUnit.Core;
using ToolRun.Services;

namespace ToolRun.Tests;

public sealed class ToolProjectLocatorTests
{
  [Test]
  public async Task Finds_Executable_Project()
  {
    using var tool = new TempTool();
    tool.Write("App/App.csproj", TempTool.Project("demo"));

    var project = ToolProjectLocator.Locate(tool.Root);

    await Assert.That(project.AssemblyName).IsEqualTo("demo");
    await Assert.That(project.TargetFramework).IsEqualTo("net10.0");
    await Assert.That(project.IsExecutable).IsTrue();
  }

  [Test]
  public async Task Ignores_Test_Projects_By_Name()
  {
    using var tool = new TempTool();
    tool.Write("App/App.csproj", TempTool.Project("demo"));
    tool.Write("App.Tests/App.Tests.csproj", TempTool.Project("demo-tests"));

    var project = ToolProjectLocator.Locate(tool.Root);

    await Assert.That(project.AssemblyName).IsEqualTo("demo");
  }

  [Test]
  public async Task Ignores_Project_Marked_As_Test()
  {
    using var tool = new TempTool();
    tool.Write("App/App.csproj", TempTool.Project("demo"));
    tool.Write("Spec/Spec.csproj", TempTool.Project("spec").Replace(
      "<AssemblyName>spec</AssemblyName>",
      "<AssemblyName>spec</AssemblyName><IsTestProject>true</IsTestProject>"));

    var project = ToolProjectLocator.Locate(tool.Root);

    await Assert.That(project.AssemblyName).IsEqualTo("demo");
  }

  [Test]
  public async Task Errors_When_Several_Executable_Projects()
  {
    using var tool = new TempTool();
    tool.Write("One/One.csproj", TempTool.Project("one"));
    tool.Write("Two/Two.csproj", TempTool.Project("two"));

    var exception = Catch(() => ToolProjectLocator.Locate(tool.Root));

    await Assert.That(exception).IsNotNull();
    await Assert.That(exception!.Message).Contains("несколько exe-проектов");
  }

  [Test]
  public async Task Errors_When_No_Executable_Project()
  {
    using var tool = new TempTool();
    tool.Write("Lib/Lib.csproj", TempTool.Project("lib", outputType: null));

    var exception = Catch(() => ToolProjectLocator.Locate(tool.Root));

    await Assert.That(exception).IsNotNull();
    await Assert.That(exception!.Message).Contains("нет проекта");
  }

  [Test]
  public async Task Defaults_AssemblyName_To_Project_File_Name()
  {
    using var tool = new TempTool();
    tool.Write("Demo/Demo.csproj", TempTool.Project("ignored").Replace(
      "<AssemblyName>ignored</AssemblyName>", ""));

    var project = ToolProjectLocator.Locate(tool.Root);

    await Assert.That(project.AssemblyName).IsEqualTo("Demo");
  }

  [Test]
  public async Task Collects_Project_References()
  {
    using var tool = new TempTool();
    tool.Write("Lib/Lib.csproj", TempTool.Project("lib", outputType: null));
    var projectFile = tool.Write("App/App.csproj", TempTool.Project("demo", projectReference: @"..\Lib\Lib.csproj"));

    var project = ToolProjectLocator.Locate(tool.Root);

    var expected = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(projectFile)!, "..", "Lib", "Lib.csproj"));
    await Assert.That(project.ProjectReferences.Count).IsEqualTo(1);
    await Assert.That(project.ProjectReferences[0]).IsEqualTo(expected);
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
