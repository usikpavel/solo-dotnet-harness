using System.Diagnostics;
using System.Text;

namespace Tools.Common.Commands;

/// <summary>Результат запуска внешней команды: код и потоки.</summary>
public sealed record ToolResult(int ExitCode, string StandardOutput, string StandardError)
{
    public bool Succeeded => ExitCode == 0;
}

/// <summary>
/// Запуск внешней команды с захватом вывода. UTF-8 — инструменты репозитория её выставляют сами.
/// </summary>
public static class CommandRunner
{
    public static async Task<ToolResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string? workingDirectory,
        CancellationToken cancellationToken)
    {
        var info = Create(fileName, workingDirectory);
        foreach (var argument in arguments)
            info.ArgumentList.Add(argument);

        return await ExecuteAsync(info, cancellationToken);
    }

    /// <summary>Запуск `run.cmd` инструмента из `Tools/`.</summary>
    public static Task<ToolResult> RunToolAsync(
        string toolDirectory,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken,
        string? workingDirectory = null,
        bool build = false)
    {
        var runCmd = Path.Combine(toolDirectory, "run.cmd");
        if (!File.Exists(runCmd))
            throw new FileNotFoundException($"не найден {runCmd}");

        // `/s /c` с явной кавычковой строкой: ArgumentList экранирует кавычки обратным слэшем,
        // а cmd.exe такого экранирования не понимает и рвёт путь с пробелами.
        var info = Create("cmd.exe", workingDirectory);
        info.Arguments = $"/d /s /c \"\"{runCmd}\" {string.Join(' ', arguments.Select(Quote))}\"";

        // проверки не собирают инструменты: пересборка на ходу ждёт 10 секунд на занятом exe (задача 214.8).
        // Шаг build включает сборку явно — иначе в свежем дереве exe ещё нет.
        if (!build)
            info.Environment["TOOLRUN_NOBUILD"] = "1";
        return ExecuteAsync(info, cancellationToken);
    }

    static ProcessStartInfo Create(string fileName, string? workingDirectory)
    {
        var info = new ProcessStartInfo(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        if (workingDirectory is not null)
            info.WorkingDirectory = workingDirectory;
        return info;
    }

    static async Task<ToolResult> ExecuteAsync(ProcessStartInfo info, CancellationToken cancellationToken)
    {
        using var process = Process.Start(info)
            ?? throw new InvalidOperationException($"не удалось запустить {info.FileName}");
        var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return new ToolResult(process.ExitCode, await stdout, await stderr);
    }

    static string Quote(string value) => $"\"{value}\"";
}
