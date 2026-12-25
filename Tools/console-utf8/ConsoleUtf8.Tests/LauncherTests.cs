using System.Diagnostics;
using System.Text;
using TUnit.Assertions;
using TUnit.Core;

namespace ConsoleUtf8.Tests;

/// <summary>
/// Запуск через batch-обёртку: аргументы с метасимволами cmd (`%`, `|`) должны доходить до команды
/// без потерь. Проверяет цепочку run.cmd → tool-run → console-utf8 → cmd.exe (задача 016).
/// </summary>
public sealed class LauncherTests
{
    [Test]
    public async Task Percent_And_Pipe_Reach_Command_Unchanged()
    {
        var toolDirectory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var runCmd = Path.Combine(toolDirectory, "run.cmd");
        await Assert.That(File.Exists(runCmd)).IsTrue();

        var startInfo = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe",
            Arguments = $"/d /s /c \"\"{runCmd}\" echo --format=\"%h|%ad|%s\"\"",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = toolDirectory,
        };

        using var process = Process.Start(startInfo)!;
        var stdout = await process.StandardOutput.ReadToEndAsync();
        var stderr = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        await Assert.That(process.ExitCode).IsEqualTo(0);
        await Assert.That(stdout).Contains("run: exit=0");
        await Assert.That(stderr).IsEmpty();

        var captured = await File.ReadAllTextAsync(
            Path.Combine(toolDirectory, ".out", "stdout.txt"), Encoding.UTF8);
        await Assert.That(captured).Contains("%h|%ad|%s");
    }
}
