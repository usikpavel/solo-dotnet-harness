using System.Text;

namespace PsUtf8Bom.Features.Conversion;

/// <summary>
/// Определяет кодировку по содержимому: BOM (UTF-32/UTF-8/UTF-16), строгий UTF-8 без BOM, иначе CP1251.
/// Нулевой байт без опознанного BOM — бинарный файл; кодировку не угадываем.
/// </summary>
public static class EncodingDetector
{
    static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    static readonly byte[] Utf32LeBom = [0xFF, 0xFE, 0x00, 0x00];
    static readonly byte[] Utf32BeBom = [0x00, 0x00, 0xFE, 0xFF];
    static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];
    static readonly byte[] Utf16LeBom = [0xFF, 0xFE];
    static readonly byte[] Utf16BeBom = [0xFE, 0xFF];

    public static EncodingKind Detect(ReadOnlySpan<byte> bytes)
    {
        // UTF-32 LE начинается с того же FF FE, что и UTF-16 LE, — четыре байта проверяем первыми.
        if (bytes.StartsWith(Utf32LeBom))
            return EncodingKind.Utf32Le;
        if (bytes.StartsWith(Utf32BeBom))
            return EncodingKind.Utf32Be;
        if (bytes.StartsWith(Utf8Bom))
            return EncodingKind.Utf8Bom;
        if (bytes.StartsWith(Utf16LeBom))
            return EncodingKind.Utf16Le;
        if (bytes.StartsWith(Utf16BeBom))
            return EncodingKind.Utf16Be;

        if (bytes.Contains((byte)0))
            return EncodingKind.Binary;

        return IsUtf8(bytes) ? EncodingKind.Utf8 : EncodingKind.Cp1251;
    }

    static bool IsUtf8(ReadOnlySpan<byte> bytes)
    {
        try
        {
            StrictUtf8.GetCharCount(bytes);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }
}
