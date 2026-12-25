using System.Diagnostics;
using System.Text;
using TUnit.Assertions;
using TUnit.Core;

namespace ToolRun.Tests;

/// <summary>
/// Запускаторы `Tools/*/run.cmd` переживают подмену файла во время работы (задача `30`): merge
/// заменяет `run.cmd`, пока он исполняется; cmd читает .cmd по байтовым смещениям и после возврата
/// из `call` исполняет обрывки нового файла — ложный код и повторный запуск инструмента.
/// </summary>
public sealed class LauncherTests
{
  const string ExitTail = "& call exit /b %%ERRORLEVEL%%";

  [Test]
  public async Task Every_Launcher_Exits_In_The_Call_Line()
  {
    var launchers = Directory
      .EnumerateFiles(Path.Combine(RepoRoot(), "Tools"), "run.cmd", SearchOption.AllDirectories)
      .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                     && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                     && !path.Contains($"{Path.DirectorySeparatorChar}Temp{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
      .ToList();

    await Assert.That(launchers.Count).IsGreaterThan(20);

    var violations = new List<string>();
    foreach (var launcher in launchers)
    {
      var lines = File.ReadAllLines(launcher);
      if (!lines.Any(line => line.Contains(ExitTail, StringComparison.Ordinal)))
      {
        violations.Add($"{launcher}: нет `{ExitTail}`");
      }

      if (lines.Any(line => line.TrimStart().StartsWith("exit /b %ERRORLEVEL%", StringComparison.Ordinal)))
      {
        violations.Add($"{launcher}: `exit /b %ERRORLEVEL%` отдельной строкой — после возврата читается подменённый файл");
      }
    }

    await Assert.That(string.Join(Environment.NewLine, violations)).IsEmpty();
  }

  [Test]
  public async Task Launcher_Does_Not_Run_Tool_Twice_When_File_Is_Rewritten()
  {
    // Лаунчер с вызовом tool-run: текстовые инструменты (md и другие) — тонкие обёртки над textkit (95.5).
    var launcher = File.ReadAllText(Path.Combine(RepoRoot(), "Tools", "status", "run.cmd"));
    // Моделируем возврат управления: merge задачи 16 заменил `call` на прямой вызов уже после старта.
    var withCall = launcher.Replace(
      "\"%ROOT%\\Tools\\tool-run\\run.cmd\"",
      "call \"%ROOT%\\Tools\\tool-run\\run.cmd\"",
      StringComparison.Ordinal);
    await Assert.That(withCall).IsNotEqualTo(launcher);

    using var dir = new TempDirectory();
    var statusDir = Path.Combine(dir.Path, "Tools", "status");
    var toolRunDir = Path.Combine(dir.Path, "Tools", "tool-run");
    Directory.CreateDirectory(statusDir);
    Directory.CreateDirectory(toolRunDir);

    File.WriteAllText(Path.Combine(statusDir, "run.cmd"), withCall, new UTF8Encoding(false));
    // «Новая версия» — как после чужого merge: вставлена кириллическая rem-строка перед вызовом.
    File.WriteAllText(
      Path.Combine(statusDir, "new.cmd"),
      withCall.Replace(
        "call \"%ROOT%\\Tools\\tool-run\\run.cmd\"",
        "rem Без call: аргументы не проходят повторный разбор, % в них сохраняется.\r\ncall \"%ROOT%\\Tools\\tool-run\\run.cmd\"",
        StringComparison.Ordinal),
      new UTF8Encoding(false));

    File.WriteAllText(
      Path.Combine(toolRunDir, "run.cmd"),
      """
      @echo off
      echo run>>"%~dp0runs.txt"
      ping -n 3 127.0.0.1 >nul
      copy /y "%~dp0..\status\new.cmd" "%~dp0..\status\run.cmd" >nul
      exit /b 0

      """,
      new UTF8Encoding(false));

    var result = Run(Path.Combine(statusDir, "run.cmd"), dir.Path);
    var runs = File.Exists(Path.Combine(toolRunDir, "runs.txt"))
      ? File.ReadAllLines(Path.Combine(toolRunDir, "runs.txt")).Length
      : 0;

    await Assert.That(result.Error).IsEmpty();
    await Assert.That(result.Code).IsEqualTo(0);
    await Assert.That(runs).IsEqualTo(1);
  }

  [Test]
  public async Task Launcher_Returns_Tool_Code_After_Call()
  {
    using var dir = new TempDirectory();
    var statusDir = Path.Combine(dir.Path, "Tools", "status");
    var toolRunDir = Path.Combine(dir.Path, "Tools", "tool-run");
    Directory.CreateDirectory(statusDir);
    Directory.CreateDirectory(toolRunDir);

    // Лаунчер с вызовом tool-run: текстовые инструменты (md и другие) — тонкие обёртки над textkit (95.5).
    var launcher = File.ReadAllText(Path.Combine(RepoRoot(), "Tools", "status", "run.cmd"));
    File.WriteAllText(
      Path.Combine(statusDir, "run.cmd"),
      launcher.Replace(
        "\"%ROOT%\\Tools\\tool-run\\run.cmd\"",
        "call \"%ROOT%\\Tools\\tool-run\\run.cmd\"",
        StringComparison.Ordinal),
      new UTF8Encoding(false));
    File.WriteAllText(Path.Combine(toolRunDir, "run.cmd"), "@echo off\r\nexit /b 7\r\n", new UTF8Encoding(false));

    var result = Run(Path.Combine(statusDir, "run.cmd"), dir.Path);

    await Assert.That(result.Code).IsEqualTo(7);
    await Assert.That(result.Error).IsEmpty();
  }

  [Test]
  public async Task Launcher_Works_From_Foreign_Working_Directory()
  {
    // Задача 51: корень репозитория определяется по пути запускатора, а не по текущему каталогу.
    using var dir = new TempDirectory();
    var launcher = Path.Combine(RepoRoot(), "Tools", "tool-run", "run.cmd");

    var result = Run("cmd.exe", dir.Path, ["/d", "/c", launcher, "status", "--check"]);

    var project = Path.Combine(RepoRoot(), "Tools", "status", "Status", "Status.csproj");
    await Assert.That(result.Code).IsEqualTo(0);
    await Assert.That(result.Error).IsEmpty();
    await Assert.That(result.Output.Contains($"project={project}", StringComparison.OrdinalIgnoreCase)).IsTrue();
  }

  static string RepoRoot()
  {
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null)
    {
      if (File.Exists(Path.Combine(directory.FullName, "AGENTS.md"))
          && Directory.Exists(Path.Combine(directory.FullName, "Tools")))
      {
        return directory.FullName;
      }

      directory = directory.Parent;
    }

    throw new InvalidOperationException($"корень репозитория (AGENTS.md) не найден от {AppContext.BaseDirectory}");
  }

  [Test]
  public async Task Launcher_Clears_Self_Copy_Variables_For_Children()
  {
    using var dir = new TempDirectory();
    var toolRunDir = Path.Combine(dir.Path, "Tools", "tool-run");
    var projectDir = Path.Combine(toolRunDir, "ToolRun");
    Directory.CreateDirectory(projectDir);
    File.WriteAllText(
      Path.Combine(toolRunDir, "run.cmd"),
      File.ReadAllText(Path.Combine(RepoRoot(), "Tools", "tool-run", "run.cmd")),
      new UTF8Encoding(false));
    File.WriteAllText(
      Path.Combine(projectDir, "ToolRun.csproj"),
      """
      <Project Sdk="Microsoft.NET.Sdk">
        <PropertyGroup>
          <TargetFramework>net10.0</TargetFramework>
          <OutputType>Exe</OutputType>
          <AssemblyName>tool-run</AssemblyName>
        </PropertyGroup>
      </Project>
      """,
      new UTF8Encoding(false));
    File.WriteAllText(
      Path.Combine(projectDir, "Program.cs"),
      """
      using System;
      using System.IO;

      var copy = Environment.GetEnvironmentVariable("TOOLRUN_SELF_COPY");
      var root = Environment.GetEnvironmentVariable("TOOLRUN_SELF_COPY_ROOT");
      File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "env.txt"), $"copy={copy};root={root}");
      return 0;
      """,
      new UTF8Encoding(false));

    var projectFile = Path.Combine(projectDir, "ToolRun.csproj");
    var build = Run("dotnet", dir.Path, ["build", projectFile, "-c", "Release", "-nologo", "-v:q"]);
    await Assert.That(build.Code).IsEqualTo(0);

    var result = Run("cmd.exe", dir.Path, ["/d", "/c", Path.Combine(toolRunDir, "run.cmd"), "run"]);

    var env = File.ReadAllText(Path.Combine(projectDir, "bin", "Release", "net10.0", "env.txt"));
    await Assert.That(result.Code).IsEqualTo(0);
    await Assert.That(env).IsEqualTo("copy=;root=");
  }

  static ProcessResult Run(string launcher, string workingDirectory)
    => Run("cmd.exe", workingDirectory, ["/d", "/c", launcher, "--", "test"]);

  static ProcessResult Run(string executable, string workingDirectory, IReadOnlyList<string> arguments)
  {
    var startInfo = new ProcessStartInfo(executable)
    {
      WorkingDirectory = workingDirectory,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      UseShellExecute = false,
      StandardOutputEncoding = Encoding.UTF8,
      StandardErrorEncoding = Encoding.UTF8,
    };
    foreach (var argument in arguments)
      startInfo.ArgumentList.Add(argument);
    startInfo.Environment.Remove("PLATFORM");
    startInfo.Environment.Remove("TOOLRUN_NOBUILD");
    startInfo.Environment.Remove("TOOLRUN_SELF_COPY");
    startInfo.Environment.Remove("TOOLRUN_SELF_COPY_ROOT");

    using var process = Process.Start(startInfo)
      ?? throw new InvalidOperationException($"не удалось запустить {executable}");
    var stdout = process.StandardOutput.ReadToEndAsync();
    var stderr = process.StandardError.ReadToEndAsync();
    process.WaitForExit();
    return new ProcessResult(process.ExitCode, stdout.Result.Trim(), stderr.Result.Trim());
  }

  sealed record ProcessResult(int Code, string Output, string Error);

  sealed class TempDirectory : IDisposable
  {
    public string Path { get; } = System.IO.Path.Combine(
      System.IO.Path.GetTempPath(), "launcher-tests", Guid.NewGuid().ToString("N"));

    public TempDirectory() => Directory.CreateDirectory(Path);

    public void Dispose()
    {
      try
      {
        Directory.Delete(Path, recursive: true);
      }
      catch (IOException)
      {
        // Тестовый каталог остался — не повод валить остальные тесты.
      }
    }
  }
}
