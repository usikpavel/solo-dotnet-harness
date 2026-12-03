using Microsoft.Extensions.Logging;
using Uml.Features.Distribution;

namespace Uml.Features.Diagrams;

/// <summary>
/// Рендер схем: `-tsvg`/`-tpng`, `-charset UTF-8`, общий конфиг (шрифт с кириллицей) и каталог результата.
/// Объём работы виден по числу созданных файлов: при ошибке в одной схеме PlantUML отрисует остальные
/// и вернёт 200, поэтому «0» в коде возврата ещё не значит «всё готово».
/// </summary>
public static class RenderCommand
{
    public static async Task<int> RunAsync(
        IReadOnlyList<string> paths,
        string? outputDirectory,
        string format,
        string configPath,
        DiagramFileCollector collector,
        PlantUmlInstaller installer,
        PlantUmlProcess process,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var files = collector.Collect(paths);
        var output = string.IsNullOrWhiteSpace(outputDirectory) ? null : Path.GetFullPath(outputDirectory);
        if (output is not null)
            Directory.CreateDirectory(output);

        var executable = await installer.EnsureAsync(cancellationToken);
        var arguments = BuildArguments(files, output, format, configPath);
        var exitCode = await process.RunAsync(executable, arguments, cancellationToken);

        var extension = format == "png" ? ".png" : ".svg";
        var produced = files.Count(file => File.Exists(OutputPath(file, output, extension)));
        var summary = $"схем: {files.Count}, готово: {produced}";

        if (exitCode == 0)
        {
            logger.LogInformation("OK: {Summary}", summary);
            return 0;
        }

        // При ошибке PlantUML рисует файл-схему с сообщением об ошибке, поэтому число созданных файлов
        // успехом не считается.
        logger.LogError("PlantUML вернул код {ExitCode}: схем: {Count}", exitCode, files.Count);
        return 1;
    }

    static List<string> BuildArguments(
        IReadOnlyList<string> files,
        string? outputDirectory,
        string format,
        string configPath)
    {
        var arguments = new List<string>
        {
            format == "png" ? "-tpng" : "-tsvg",
            "-charset",
            "UTF-8",
        };

        if (File.Exists(configPath))
        {
            arguments.Add("-config");
            arguments.Add(configPath);
        }

        if (outputDirectory is not null)
        {
            arguments.Add("-o");
            arguments.Add(outputDirectory);
        }

        arguments.AddRange(files);
        return arguments;
    }

    static string OutputPath(string source, string? outputDirectory, string extension)
        => Path.Combine(
            outputDirectory ?? Path.GetDirectoryName(source)!,
            Path.GetFileNameWithoutExtension(source) + extension);
}
