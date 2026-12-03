using System.Text;

namespace PsUtf8Bom.Features.Conversion;

/// <summary>
/// Переводит текстовый файл в UTF-8 с BOM из определённой кодировки.
/// Batch-файлы (.cmd/.bat) не трогаем никогда: BOM ломает первую строку.
/// </summary>
public sealed class BomConverter
{
    static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);
    static readonly Encoding Utf32Le = new UTF32Encoding(bigEndian: false, byteOrderMark: true);
    static readonly Encoding Utf32Be = new UTF32Encoding(bigEndian: true, byteOrderMark: true);

    /// <param name="check">Только проверить: файл не пишется, результат — <see cref="ConversionStatus.WouldConvert"/>.</param>
    public ConversionResult Convert(string path, bool check)
    {
        if (IsBatchFile(path))
            return new ConversionResult(path, null, ConversionStatus.SkippedBatch);

        var bytes = File.ReadAllBytes(path);
        var kind = EncodingDetector.Detect(bytes);

        return kind switch
        {
            EncodingKind.Utf8Bom => new ConversionResult(path, kind, ConversionStatus.AlreadyUtf8Bom),
            EncodingKind.Binary => new ConversionResult(path, kind, ConversionStatus.SkippedBinary),
            _ when check => new ConversionResult(path, kind, ConversionStatus.WouldConvert),
            _ => Write(path, bytes, kind),
        };
    }

    static ConversionResult Write(string path, byte[] bytes, EncodingKind kind)
    {
        File.WriteAllText(path, Decode(bytes, kind), Utf8WithBom);
        return new ConversionResult(path, kind, ConversionStatus.Converted);
    }

    static string Decode(byte[] bytes, EncodingKind kind) => kind switch
    {
        EncodingKind.Utf8 => Encoding.UTF8.GetString(bytes),
        EncodingKind.Utf16Le => Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2),
        EncodingKind.Utf16Be => Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2),
        EncodingKind.Utf32Le => Utf32Le.GetString(bytes, 4, bytes.Length - 4),
        EncodingKind.Utf32Be => Utf32Be.GetString(bytes, 4, bytes.Length - 4),
        EncodingKind.Cp1251 => LegacyEncodings.Cp1251.GetString(bytes),
        _ => throw new InvalidOperationException($"Кодировка {kind} не конвертируется."),
    };

    static bool IsBatchFile(string path)
        => Path.GetExtension(path) is { } extension
            && (extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".bat", StringComparison.OrdinalIgnoreCase));
}
