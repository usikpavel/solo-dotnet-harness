using System.Text;

namespace Tools.Common.Text;

/// <summary>Файл не в UTF-8 (или в UTF-16/UTF-32) — читать его как текст нельзя.</summary>
public sealed class TextEncodingException(string path, string reason)
    : Exception($"{path}: {reason}; expected UTF-8 (with or without BOM)")
{
    public string Path { get; } = path;
}

/// <summary>
/// Чтение и запись текстовых файлов только как UTF-8: BOM распознаётся, невалидные байты — ошибка,
/// а не тихая замена на `U+FFFD` (иначе файл в CP1251 читается «мусором» и записывается обратно испорченным).
/// </summary>
public static class Utf8TextFile
{
    static readonly byte[] Bom = [0xEF, 0xBB, 0xBF];
    static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Прочитать файл: UTF-8 с BOM или без; UTF-16/UTF-32 и невалидный UTF-8 — <see cref="TextEncodingException"/>.</summary>
    public static (string Text, bool HasBom) Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (HasUtf16Or32Bom(bytes))
            throw new TextEncodingException(path, "file is UTF-16/UTF-32");

        var hasBom = bytes.Length >= 3 && bytes[0] == Bom[0] && bytes[1] == Bom[1] && bytes[2] == Bom[2];
        var offset = hasBom ? 3 : 0;
        try
        {
            return (Strict.GetString(bytes, offset, bytes.Length - offset), hasBom);
        }
        catch (DecoderFallbackException)
        {
            throw new TextEncodingException(
                path,
                "invalid UTF-8 (looks like a single-byte encoding such as CP1251)");
        }
    }

    /// <summary>Записать файл в UTF-8, сохранив наличие BOM у исходного файла.</summary>
    public static void Write(string path, string text, bool withBom)
        => File.WriteAllText(path, text, new UTF8Encoding(withBom));

    static bool HasUtf16Or32Bom(byte[] bytes) =>
        bytes.Length >= 4 && ((bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0 && bytes[3] == 0)
            || (bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 0xFE && bytes[3] == 0xFF))
        || (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)));
}
