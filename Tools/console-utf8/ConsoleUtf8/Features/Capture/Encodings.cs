using System.Text;

namespace ConsoleUtf8.Features.Capture;

/// <summary>
/// Кодировки, в которых команда может отдать вывод: имя из `--enc` и определение по байтам.
/// </summary>
public static class Encodings
{
    static readonly UTF8Encoding StrictUtf8 = new(false, true);

    static Encodings() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static Encoding ByName(string name) => name.ToLowerInvariant() switch
    {
        "utf8" => new UTF8Encoding(false),
        "utf8bom" => new UTF8Encoding(true),
        "cp1251" => Encoding.GetEncoding(1251),
        "cp866" => Encoding.GetEncoding(866),
        "cp936" => Encoding.GetEncoding(936),
        "utf16" => Encoding.Unicode,
        "utf16be" => Encoding.BigEndianUnicode,
        _ => throw new ArgumentException($"unknown encoding: {name}", nameof(name)),
    };

    /// <summary>
    /// BOM → UTF-16/UTF-8; иначе строгий UTF-8; иначе CP866 (кодовая страница консоли).
    /// </summary>
    public static string Detect(byte[] bytes)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return "utf16";
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return "utf16be";
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return "utf8bom";

        return IsUtf8(bytes) ? "utf8" : "cp866";
    }

    static bool IsUtf8(byte[] bytes)
    {
        try
        {
            StrictUtf8.GetString(bytes);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }
}
