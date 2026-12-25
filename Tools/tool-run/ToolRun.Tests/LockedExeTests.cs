using System.Diagnostics;
using System.Text;
using TUnit.Assertions;
using TUnit.Core;

namespace ToolRun.Tests;

/// <summary>
/// Занятый exe не должен приводить к тихой работе на старой сборке (задача 49):
/// либо свежий бинарник, либо явная ошибка.
/// </summary>
public sealed class LockedExeTests
{
  static readonly DateTime BaseTime = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

  [Test]
  public async Task Target_Exe_Locked_Stops_With_Error_Instead_Of_Running_Old_Build()
  {
    using var tool = new TempTool();
    tool.Write("App/App.csproj", TempTool.Project("tool-run"));
    tool.Write("App/Program.cs", "// code");
    tool.Touch("App/App.csproj", BaseTime);
    tool.Touch("App/Program.cs", BaseTime.AddMinutes(1));

    var bin = tool.BinDirectory;
    Directory.CreateDirectory(bin);
    foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory))
    {
      var name = Path.GetFileName(file);
      if (!IsToolRunOutput(name))
        continue;

      var destination = Path.Combine(bin, name);
      File.Copy(file, destination, overwrite: true);
      File.SetLastWriteTimeUtc(destination, BaseTime);
    }

    var executable = Path.Combine(bin, "tool-run.exe");
    using var hold = new FileStream(executable, FileMode.Open, FileAccess.Read, FileShare.None);

    var result = Run(
      Path.Combine(AppContext.BaseDirectory, "tool-run.exe"),
      RepoRoot(),
      [Path.Combine(tool.Root, "App"), "--", "self-check"]);

    await Assert.That(result.Code).IsNotEqualTo(0);
    await Assert.That(result.Output.Contains("self:")).IsFalse();
    await Assert.That(result.Error.Contains("сборка невозможна")).IsTrue();
    await Assert.That(result.Error.Contains("старая сборка")).IsFalse();
  }

  [Test]
  public async Task Self_Build_Locked_Fails_Instead_Of_Running_Old_Build()
  {
    using var tool = new TempTool();
    var launcher = File.ReadAllText(Path.Combine(RepoRoot(), "Tools", "tool-run", "run.cmd"));
    tool.Write("Tools/tool-run/run.cmd", launcher);
    tool.Write("Tools/tool-run/ToolRun/ToolRun.csproj", TempTool.Project("tool-run"));
    var program = tool.Write("Tools/tool-run/ToolRun/Program.cs", """
      using System;
      using System.IO;

      if (args.Length > 0 && args[0] == "self-check")
      {
        Console.WriteLine("self: fresh=false");
        return 1;
      }

      File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "old-ran.txt"), "old");
      return 0;
      """);

    var projectFile = Path.Combine(tool.Root, "Tools", "tool-run", "ToolRun", "ToolRun.csproj");
    var build = Run("dotnet", tool.Root, ["build", projectFile, "-c", "Release", "-nologo", "-v:q"]);
    await Assert.That(build.Code).IsEqualTo(0);
    File.SetLastWriteTimeUtc(program, DateTime.UtcNow.AddMinutes(5));

    var bin = Path.Combine(tool.Root, "Tools", "tool-run", "ToolRun", "bin", "Release", "net10.0");
    using var exeLock = new FileStream(Path.Combine(bin, "tool-run.exe"), FileMode.Open, FileAccess.Read, FileShare.None);
    using var dllLock = new FileStream(Path.Combine(bin, "tool-run.dll"), FileMode.Open, FileAccess.Read, FileShare.None);

    var result = Run(
      "cmd.exe",
      tool.Root,
      ["/d", "/c", Path.Combine(tool.Root, "Tools", "tool-run", "run.cmd"), "run"]);

    await Assert.That(result.Code).IsEqualTo(1);
    await Assert.That(File.Exists(Path.Combine(bin, "old-ran.txt"))).IsFalse();
    await Assert.That(result.Output.Contains("запускаю существующий exe")).IsFalse();
    await Assert.That(result.Output.Contains("запуск остановлен")).IsTrue();
  }

  static bool IsToolRunOutput(string name) =>
    name.StartsWith("tool-run.", StringComparison.OrdinalIgnoreCase)
    || name.StartsWith("Tools.Common.", StringComparison.OrdinalIgnoreCase)
    || name.StartsWith("Tools.Harness.", StringComparison.OrdinalIgnoreCase)
    || name.StartsWith("Microsoft.Extensions.", StringComparison.OrdinalIgnoreCase);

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

    using var process = Process.Start(startInfo)
      ?? throw new InvalidOperationException($"не удалось запустить {executable}");
    var output = process.StandardOutput.ReadToEndAsync();
    var error = process.StandardError.ReadToEndAsync();
    process.WaitForExit();
    return new ProcessResult(process.ExitCode, output.Result.Trim(), error.Result.Trim());
  }

  sealed record ProcessResult(int Code, string Output, string Error);
}
