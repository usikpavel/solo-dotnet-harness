namespace TextEol.Features.LineEndings;

/// <summary>Целевой перевод строк.</summary>
public enum LineEndingKind
{
    /// <summary>CRLF — политика рабочей копии репозитория.</summary>
    Crlf,

    /// <summary>LF — представление в репозитории.</summary>
    Lf,
}

public static class LineEndingKindExtensions
{
    public static string ToArgument(this LineEndingKind kind)
        => kind == LineEndingKind.Crlf ? "crlf" : "lf";

    public static LineEndingKind Parse(string? value) => value?.ToLowerInvariant() switch
    {
        "crlf" => LineEndingKind.Crlf,
        "lf" => LineEndingKind.Lf,
        _ => throw new ArgumentException($"Неизвестный перевод строк: {value} (допустимо crlf или lf)."),
    };
}
