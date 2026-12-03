using Microsoft.Extensions.Logging;

namespace TextEol.Features.LineEndings.Cli;

/// <summary>
/// Обходит файлы по переданным путям, приводит переводы строк и печатает итог одной строкой.
/// Код возврата: 0 — всё обработано, 1 — были файлы, которые не удалось переписать.
/// </summary>
public static class ConvertCommand
{
    public static int Run(
        IReadOnlyList<string> paths,
        LineEndingKind target,
        bool list,
        bool check,
        LineEndingNormalizer normalizer,
        ILogger logger)
    {
        var files = Collect(paths);
        var converted = 0;
        var failed = 0;

        foreach (var file in files)
        {
            try
            {
                var result = normalizer.Normalize(file, target, write: !check);
                if (result.Status != NormalizationStatus.Converted)
                    continue;

                converted++;
                if (list)
                    logger.LogInformation("{File}", result.Path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                failed++;
                logger.LogWarning("{File}: {Message}", file, exception.Message);
            }
        }

        logger.LogInformation(
            check
                ? "scanned: {Scanned}, would change to {Target}: {Converted}, failed: {Failed}"
                : "scanned: {Scanned}, converted to {Target}: {Converted}, failed: {Failed}",
            files.Count,
            target.ToArgument(),
            converted,
            failed);

        return failed > 0 || (check && converted > 0) ? 1 : 0;
    }

    /// <summary>
    /// Собирает файлы по всем путям до начала работы: путь без файлов — исключение,
    /// иначе часть списка осталась бы уже переписанной.
    /// Один и тот же файл, попавший в два пути, обрабатывается один раз.
    /// </summary>
    static List<string> Collect(IReadOnlyList<string> paths)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<string>();

        foreach (var path in paths)
        {
            var collected = FileWalker.Collect(path);
            if (collected.Count == 0)
                throw new FileNotFoundException($"Файлы не найдены: {path}.");

            foreach (var file in collected)
                if (seen.Add(file))
                    files.Add(file);
        }

        return files;
    }
}
