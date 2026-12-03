using System.Diagnostics;

namespace ConsoleUtf8.Features.Capture;

/// <summary>Что осталось от запущенной команды: код возврата и сырые байты потоков.</summary>
public sealed record CaptureResult(int ExitCode, byte[] StandardOutput, byte[] StandardError);

/// <summary>Запуск чужой командной строки через `cmd.exe` с захватом stdout/stderr байтами.</summary>
public static class ProcessCapture
{
    public static CaptureResult Run(string commandLine)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe",
            Arguments = "/d /s /c \"" + commandLine + "\"",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = Environment.CurrentDirectory,
        };

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("cmd.exe did not start");
        using var stdout = new MemoryStream();
        using var stderr = new MemoryStream();

        var copyOut = process.StandardOutput.BaseStream.CopyToAsync(stdout);
        var copyErr = process.StandardError.BaseStream.CopyToAsync(stderr);

        process.WaitForExit();
        Task.WaitAll(copyOut, copyErr);

        return new CaptureResult(process.ExitCode, stdout.ToArray(), stderr.ToArray());
    }
}
