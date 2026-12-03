namespace TextEol.Features.LineEndings;

/// <summary>Что сделано с одним файлом.</summary>
public enum NormalizationStatus
{
    /// <summary>Файл перезаписан с целевым переводом строк.</summary>
    Converted,

    /// <summary>Перевод строк уже целевой — файл не тронут.</summary>
    AlreadyNormalized,

    /// <summary>В первых байтах есть 0x00 — бинарный файл, пропущен.</summary>
    SkippedBinary,
}

public sealed record NormalizationResult(string Path, NormalizationStatus Status);
