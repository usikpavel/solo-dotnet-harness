using Microsoft.Extensions.Logging;
using Uml.Features.Distribution;

namespace Uml.Features.Diagrams;

/// <summary>
/// Проверка синтаксиса без отрисовки: `-checkonly` возвращает 0, 100 (нет схемы в файле) или 200 (ошибки).
/// Для `Tools/check` любой ненулевой код — провал.
/// </summary>
public static class CheckCommand
{
    public static async Task<int> RunAsync(
        IReadOnlyList<string> paths,
        string configPath,
        DiagramFileCollector collector,
        PlantUmlInstaller installer,
        PlantUmlProcess process,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var files = collector.Collect(paths);
        var executable = await installer.EnsureAsync(cancellationToken);

        var arguments = new List<string> { "-checkonly", "-charset", "UTF-8" };
        if (File.Exists(configPath))
        {
            arguments.Add("-config");
            arguments.Add(configPath);
        }
        arguments.AddRange(files);

        var exitCode = await process.RunAsync(executable, arguments, cancellationToken);
        if (exitCode == 0)
        {
            logger.LogInformation("OK: проверено схем: {Count}", files.Count);
            return 0;
        }

        logger.LogError("Синтаксис: ошибки (код {ExitCode}), схем: {Count}", exitCode, files.Count);
        return 1;
    }
}
