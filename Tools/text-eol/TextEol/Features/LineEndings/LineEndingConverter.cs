namespace TextEol.Features.LineEndings;

/// <summary>
/// Байтовое преобразование переводов строк: содержимое не декодируется,
/// поэтому кодировка и BOM сохраняются.
/// </summary>
public static class LineEndingConverter
{
    public static byte[] Convert(ReadOnlySpan<byte> bytes, LineEndingKind target)
        => target == LineEndingKind.Crlf ? ToCrlf(bytes) : ToLf(bytes);

    static byte[] ToCrlf(ReadOnlySpan<byte> bytes)
    {
        var added = 0;
        for (var i = 0; i < bytes.Length; i++)
        {
            if (IsBareLf(bytes, i))
                added++;
        }

        var result = new byte[bytes.Length + added];
        var position = 0;
        for (var i = 0; i < bytes.Length; i++)
        {
            if (IsBareLf(bytes, i))
                result[position++] = 0x0D;
            result[position++] = bytes[i];
        }

        return result;
    }

    static byte[] ToLf(ReadOnlySpan<byte> bytes)
    {
        var removed = 0;
        for (var i = 0; i + 1 < bytes.Length; i++)
        {
            if (IsCrBeforeLf(bytes, i))
                removed++;
        }

        var result = new byte[bytes.Length - removed];
        var position = 0;
        for (var i = 0; i < bytes.Length; i++)
        {
            if (IsCrBeforeLf(bytes, i))
                continue;
            result[position++] = bytes[i];
        }

        return result;
    }

    static bool IsBareLf(ReadOnlySpan<byte> bytes, int index)
        => bytes[index] == 0x0A && (index == 0 || bytes[index - 1] != 0x0D);

    static bool IsCrBeforeLf(ReadOnlySpan<byte> bytes, int index)
        => bytes[index] == 0x0D && bytes[index + 1] == 0x0A;
}
