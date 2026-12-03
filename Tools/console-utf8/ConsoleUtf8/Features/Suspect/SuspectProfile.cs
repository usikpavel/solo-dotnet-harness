using System.Globalization;
using System.Text.Json;

namespace ConsoleUtf8.Features.Suspect;

/// <summary>Диапазон Unicode, который профиль считает ожидаемым.</summary>
public readonly record struct UnicodeRange(int From, int To)
{
    public bool Contains(char symbol) => symbol >= From && symbol <= To;
}

/// <summary>
/// Профиль ожидаемого текста для `suspect`: диапазоны Unicode и ожидаемая кодировка вывода.
/// Файла нет — действует кириллический профиль по умолчанию.
/// </summary>
public sealed record SuspectProfile(string Name, string? Encoding, IReadOnlyList<UnicodeRange> Ranges)
{
    public static SuspectProfile Default { get; } = new(
        "cyrillic",
        null,
        [
            new(0x00A0, 0x00FF),
            new(0x0400, 0x052F),
            new(0x1C80, 0x1C8F),
            new(0x2000, 0x206F),
            new(0x2DE0, 0x2DFF),
            new(0xA640, 0xA69F),
        ]);

    public static SuspectProfile Load(string path) =>
        File.Exists(path) ? Parse(File.ReadAllText(path)) : Default;

    public static SuspectProfile Parse(string json)
    {
        var dto = JsonSerializer.Deserialize<ProfileDto>(json, Options)
                  ?? throw new InvalidOperationException("profile: пустой JSON");
        if (string.IsNullOrWhiteSpace(dto.Name))
            throw new InvalidOperationException("profile: не задано name");
        if (dto.Ranges is not { Length: > 0 })
            throw new InvalidOperationException("profile: не заданы ranges");

        return new SuspectProfile(dto.Name, dto.Encoding, dto.Ranges.Select(ParseRange).ToArray());
    }

    static UnicodeRange ParseRange(string value)
    {
        var parts = value.Split('-', 2, StringSplitOptions.TrimEntries);
        var from = ParseCodePoint(parts[0]);
        var to = parts.Length == 2 ? ParseCodePoint(parts[1]) : from;
        if (to < from)
            throw new InvalidOperationException($"profile: диапазон {value} перевёрнут");
        return new UnicodeRange(from, to);
    }

    static int ParseCodePoint(string value)
    {
        if (!value.StartsWith("U+", StringComparison.OrdinalIgnoreCase)
            || !int.TryParse(value[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
            throw new InvalidOperationException($"profile: не U+XXXX: {value}");
        return code;
    }

    static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    sealed record ProfileDto(string? Name, string? Encoding, string[]? Ranges);
}
