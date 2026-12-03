namespace PsUtf8Bom.Features.Conversion;

/// <summary>Кодировка, определённая по содержимому файла.</summary>
public enum EncodingKind
{
    /// <summary>UTF-8 без BOM (валидная последовательность).</summary>
    Utf8,

    /// <summary>UTF-8 с BOM — конвертировать нечего.</summary>
    Utf8Bom,

    Utf16Le,
    Utf16Be,
    Utf32Le,
    Utf32Be,

    /// <summary>Однобайтовая ANSI-кодировка русской Windows — байты ≥ 0x80, не сложившиеся в UTF-8.</summary>
    Cp1251,

    /// <summary>Не текст: есть нулевой байт и BOM не опознан.</summary>
    Binary,
}
