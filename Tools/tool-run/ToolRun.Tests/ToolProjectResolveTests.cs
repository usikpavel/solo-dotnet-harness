using TUnit.Assertions;
using TUnit.Core;
using ToolRun.Services;

namespace ToolRun.Tests;

public sealed class ToolProjectResolveTests
{
  [Test]
  public async Task Resolves_By_Tool_Name()
  {
    using var tool = new TempTool();
    tool.Write("Tools/demo/Demo/Demo.csproj", TempTool.Project("demo"));

    var project = ToolProjectLocator.Resolve("demo", tool.Root);

    await Assert.That(project.AssemblyName).IsEqualTo("demo");
  }

  [Test]
  public async Task Resolves_By_Project_File()
  {
    using var tool = new TempTool();
    var file = tool.Write("App/App.csproj", TempTool.Project("demo"));

    var project = ToolProjectLocator.Resolve(file, tool.Root);

    await Assert.That(project.ProjectFile).IsEqualTo(Path.GetFullPath(file));
  }

  [Test]
  public async Task Resolves_By_Executable()
  {
    using var tool = new TempTool();
    tool.Write("App/App.csproj", TempTool.Project("demo"));
    var exe = tool.Write("App/bin/Release/net10.0/demo.exe", "");

    var project = ToolProjectLocator.Resolve(exe, tool.Root);

    await Assert.That(project.AssemblyName).IsEqualTo("demo");
  }

  [Test]
  public async Task Errors_When_Tool_Not_Found()
  {
    using var tool = new TempTool();

    var exception = Catch(() => ToolProjectLocator.Resolve("missing", tool.Root));

    await Assert.That(exception).IsNotNull();
    await Assert.That(exception!.Message).Contains("инструмент не найден");
  }

  [Test]
  public async Task Collects_Tool_Dependencies()
  {
    using var tool = new TempTool();
    tool.Write("Cli/Cli.csproj", TempTool.Project("cli"));
    var projectFile = tool.Write("App/App.csproj", TempTool.Project("demo")
      .Replace("</Project>", """
        <ItemGroup>
          <ToolDependency Include="..\Cli\Cli.csproj" />
        </ItemGroup>
        </Project>
        """));

    var project = ToolProjectLocator.Load(projectFile);

    await Assert.That(project.Dependencies.Count).IsEqualTo(1);
    await Assert.That(project.Dependencies[0]).EndsWith("Cli.csproj");
  }

  [Test]
  public async Task Collects_Copied_Content()
  {
    using var tool = new TempTool();
    tool.Write("App/appsettings.json", "{}");
    tool.Write("App/icons/a.svg", "<svg/>");
    var projectFile = tool.Write("App/App.csproj", TempTool.Project("demo")
      .Replace("</Project>", """
        <ItemGroup>
          <None Include="appsettings.json" CopyToOutputDirectory="PreserveNewest" />
          <Content Include="icons\**\*" CopyToOutputDirectory="PreserveNewest" />
        </ItemGroup>
        </Project>
        """));

    var project = ToolProjectLocator.Load(projectFile);

    await Assert.That(project.ContentFiles.Count).IsEqualTo(2);
    await Assert.That(project.ContentFiles.Any(file => file.EndsWith("a.svg"))).IsTrue();
  }

  [Test]
  public async Task Inherits_TargetFramework_From_Directory_Build_Props()
  {
    using var tool = new TempTool();
    tool.Write("Directory.Build.props", """
      <Project>
        <PropertyGroup>
          <TargetFramework>net10.0</TargetFramework>
        </PropertyGroup>
      </Project>
      """);
    var projectFile = tool.Write("Cli/Cli.csproj", """
      <Project Sdk="Microsoft.NET.Sdk">
        <PropertyGroup>
          <OutputType>Exe</OutputType>
          <AssemblyName>cli</AssemblyName>
        </PropertyGroup>
      </Project>
      """);

    var project = ToolProjectLocator.Load(projectFile);

    await Assert.That(project.TargetFramework).IsEqualTo("net10.0");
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
