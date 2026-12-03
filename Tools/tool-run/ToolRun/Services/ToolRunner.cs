using System.Diagnostics;

namespace ToolRun.Services;

/// <summary>Запуск exe инструмента с теми же аргументами; stdio наследуется, код возврата — как у него.</summary>
internal static class ToolRunner
{
  public static int Run(string executable, IReadOnlyList<string> arguments)
  {
    var startInfo = new ProcessStartInfo(executable) { UseShellExecute = false };
    foreach (var argument in arguments)
      startInfo.ArgumentList.Add(argument);

    using var process = Process.Start(startInfo)
      ?? throw new InvalidOperationException($"не удалось запустить {executable}");

    process.WaitForExit();
    return process.ExitCode;
  }
}
