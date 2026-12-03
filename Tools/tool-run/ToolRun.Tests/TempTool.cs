namespace ToolRun.Tests;

/// <summary>
/// Временный каталог инструмента: `.csproj`, исходники и exe с заданным временем правки.
/// Нужен, чтобы проверять поиск проекта и свежесть без настоящей сборки.
/// </summary>
internal sealed class TempTool : IDisposable
{
  public string Root { get; }

  public TempTool()
  {
    Root = Path.Combine(Path.GetTempPath(), "tool-run-tests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Root);
  }

  /// <summary>Каталог вывода: от него `self-check` поднимается к своему `*.csproj`.</summary>
  public string BinDirectory => Path.Combine(Root, "App", "bin", "Release", "net10.0");

  /// <summary>Инструмент с собранным exe: исходники — `sourceTime`, exe — `exeTime`.</summary>
  public static TempTool WithBuiltExe(DateTime sourceTime, DateTime exeTime)
  {
    var tool = new TempTool();
    tool.Write("App/App.csproj", Project("demo"));
    tool.Write("App/Program.cs", "// code");
    tool.Write("App/bin/Release/net10.0/demo.exe", "");
    tool.Touch("App/App.csproj", sourceTime.AddMinutes(-1));
    tool.Touch("App/Program.cs", sourceTime);
    tool.Touch("App/bin/Release/net10.0/demo.exe", exeTime);
    return tool;
  }

  public string Write(string relativePath, string content)
  {
    var path = Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, content);
    return path;
  }

  public void Touch(string relativePath, DateTime time)
  {
    var path = Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
    File.SetLastWriteTimeUtc(path, time);
  }

  public static string Project(string assemblyName, string? outputType = "Exe", string? projectReference = null)
  {
    var reference = projectReference is null
      ? ""
      : $"""
        <ItemGroup>
          <ProjectReference Include="{projectReference}" />
        </ItemGroup>
        """;
    var output = outputType is null ? "" : $"<OutputType>{outputType}</OutputType>";
    return $"""
      <Project Sdk="Microsoft.NET.Sdk">
        <PropertyGroup>
          <TargetFramework>net10.0</TargetFramework>
          {output}
          <AssemblyName>{assemblyName}</AssemblyName>
        </PropertyGroup>
        {reference}
      </Project>
      """;
  }

  public void Dispose()
  {
    try
    {
      if (Directory.Exists(Root))
        Directory.Delete(Root, recursive: true);
    }
    catch (IOException)
    {
      // Тестовый каталог остался — не повод валить остальные тесты.
    }
  }
}
