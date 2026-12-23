using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Crosslinks.Features.Check.Dto;

/// <summary>Локальные настройки: корень клонов публичных репозиториев (в git не хранится).</summary>
public sealed record CrosslinksSettingsDto
{
    [JsonPropertyName("clonesRoot")]
    public string? ClonesRoot { get; init; }

    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static CrosslinksSettingsDto Load(string path)
    {
        if (!File.Exists(path))
            throw new InvalidOperationException(
                $"не найден файл настроек: {path}; создайте его с полем clonesRoot или задайте --clones");

        var json = File.ReadAllText(path, Encoding.UTF8);
        return JsonSerializer.Deserialize<CrosslinksSettingsDto>(json, Options)
            ?? throw new InvalidOperationException($"файл настроек пуст: {path}");
    }
}
