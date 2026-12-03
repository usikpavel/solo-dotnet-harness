namespace PsUtf8Bom.Features.Conversion;

/// <summary>Итог обработки одного файла: путь, найденная кодировка (null — файл не читался) и действие.</summary>
public sealed record ConversionResult(string Path, EncodingKind? Detected, ConversionStatus Status);
