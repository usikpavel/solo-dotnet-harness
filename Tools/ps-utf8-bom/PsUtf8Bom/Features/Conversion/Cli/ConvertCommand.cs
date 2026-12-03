using Microsoft.Extensions.Logging;

namespace PsUtf8Bom.Features.Conversion.Cli;

/// <summary>
/// Обходит файлы, печатает по строке на файл. Код возврата: 0 — нарушений нет,
/// 1 — есть файлы, требующие конвертации (режим проверки).
/// </summary>
public static class ConvertCommand
{
    public static int Run(ConversionRequest request, BomConverter converter, ILogger logger)
    {
        var files = FileTargets.Collect(request.Path, request.Filter, request.Recurse);
        if (files.Count == 0)
            throw new FileNotFoundException($"Файлы не найдены: {request.Path} (шаблон {request.Filter}).");

        var violations = 0;
        foreach (var file in files)
        {
            var result = converter.Convert(file, request.Check);
            if (result.Status == ConversionStatus.WouldConvert)
            {
                violations++;
                logger.LogWarning("{File}: {Encoding} — {Action}", result.Path, Describe(result.Detected), Describe(result.Status));
            }
            else
            {
                logger.LogInformation("{File}: {Encoding} — {Action}", result.Path, Describe(result.Detected), Describe(result.Status));
            }
        }

        if (request.Check)
            logger.LogInformation("Проверено файлов: {Total}; требуют конвертации: {Violations}.", files.Count, violations);

        return violations > 0 ? 1 : 0;
    }

    static string Describe(EncodingKind? kind) => kind switch
    {
        EncodingKind.Utf8 => "utf-8",
        EncodingKind.Utf8Bom => "utf-8 BOM",
        EncodingKind.Utf16Le => "utf-16 LE",
        EncodingKind.Utf16Be => "utf-16 BE",
        EncodingKind.Utf32Le => "utf-32 LE",
        EncodingKind.Utf32Be => "utf-32 BE",
        EncodingKind.Cp1251 => "cp1251",
        EncodingKind.Binary => "binary",
        null => "—",
        _ => kind?.ToString() ?? "—",
    };

    static string Describe(ConversionStatus status) => status switch
    {
        ConversionStatus.Converted => "сконвертирован в UTF-8 с BOM",
        ConversionStatus.AlreadyUtf8Bom => "уже UTF-8 с BOM",
        ConversionStatus.WouldConvert => "требует конвертации",
        ConversionStatus.SkippedBinary => "пропущен: бинарный файл",
        ConversionStatus.SkippedBatch => "пропущен: .cmd/.bat — BOM ломает первую строку",
        _ => status.ToString(),
    };
}
