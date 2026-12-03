using System.Diagnostics;
using System.Text;

namespace Issues.Common;

/// <summary>
/// Вызов git с UTF-8 и без экранирования путей: результат разбирает C#, а не консоль,
/// поэтому кириллица и пробелы в путях приходят как есть.
/// stdin закрыт — иначе в MCP-сервере git наследует протокольный поток и мешает обмену.
/// Трассировка команд включается переменной окружения ISSUES_GIT_TRACE=1 (вывод в stderr).
/// </summary>
public static class GitCommand
{
    private static readonly bool Trace = Environment.GetEnvironmentVariable("ISSUES_GIT_TRACE") == "1";

    public static string Run(string workingDirectory, params string[] args)
    {
        var psi = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add("core.quotepath=false");
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        var started = Stopwatch.StartNew();
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Не удалось запустить git.");
        process.StandardInput.Close();

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(60000))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"git {string.Join(' ', args)} не завершился за 60 секунд");
        }

        var stdout = stdoutTask.GetAwaiter().GetResult();
        var stderr = stderrTask.GetAwaiter().GetResult();
        if (Trace)
        {
            Console.Error.WriteLine(
                $"git {string.Join(' ', args)}: exit={process.ExitCode}, {started.ElapsedMilliseconds} ms");
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"git {string.Join(' ', args)} завершился с кодом {process.ExitCode}: {stderr.Trim()}");
        }

        return stdout;
    }
}
