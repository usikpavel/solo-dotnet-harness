namespace PsUtf8Bom.Features.Conversion.Cli;

/// <summary>Разобранные аргументы команды перевода.</summary>
public sealed record ConversionRequest(string Path, string Filter, bool Recurse, bool Check);
