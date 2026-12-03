using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Uml.Features.Diagrams;

/// <summary>
/// Запуск native-сборки PlantUML: аргументы передаются списком (без склейки в строку), вывод читается
/// в UTF-8. Код возврата PlantUML отдаётся как есть: 0 — успех, 100 — нет схемы, 200 — ошибки синтаксиса.
/// </summary>
public sealed class PlantUmlProcess(ILogger<PlantUmlProcess> logger)
{
    public async Task<int> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(executable)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        logger.LogDebug("PlantUML: {Arguments}", string.Join(' ', arguments));

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"не удалось запустить {executable}");

        var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);

        var output = string.Join(
            Environment.NewLine,
            new[] { await stdout, await stderr }
                .Where(text => !string.IsNullOrWhiteSpace(text))
                .Select(text => text.TrimEnd()));
        if (output.Length > 0)
            logger.LogInformation("{Output}", output);

        return process.ExitCode;
    }
}
