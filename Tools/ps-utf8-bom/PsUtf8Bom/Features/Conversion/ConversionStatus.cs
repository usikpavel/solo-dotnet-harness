namespace PsUtf8Bom.Features.Conversion;

/// <summary>Что сделано с файлом (или что было бы сделано в режиме проверки).</summary>
public enum ConversionStatus
{
    /// <summary>Файл перезаписан в UTF-8 с BOM.</summary>
    Converted,

    /// <summary>Файл уже в UTF-8 с BOM — не тронут.</summary>
    AlreadyUtf8Bom,

    /// <summary>Режим проверки: файл требует конвертации, но не тронут.</summary>
    WouldConvert,

    /// <summary>Не текст — пропущен.</summary>
    SkippedBinary,

    /// <summary>BOM ломает первую строку batch-файла — пропущен всегда.</summary>
    SkippedBatch,
}
