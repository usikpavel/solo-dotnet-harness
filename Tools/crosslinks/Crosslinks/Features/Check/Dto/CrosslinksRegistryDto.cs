using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Crosslinks.Features.Check.Dto;

/// <summary>
/// Реестр связей публичных репозиториев: текущий репозиторий, URL репозиториев и пары
/// «потребитель → зависимость». Один файл на все связи.
/// </summary>
public sealed record CrosslinksRegistryDto
{
    [JsonPropertyName("current")]
    public string Current { get; init; } = "";

    [JsonPropertyName("repositories")]
    public IReadOnlyDictionary<string, CrosslinksRepositoryDto> Repositories { get; init; }
        = new Dictionary<string, CrosslinksRepositoryDto>();

    [JsonPropertyName("links")]
    public IReadOnlyList<CrosslinksLinkDto> Links { get; init; } = [];

    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static CrosslinksRegistryDto Load(string path)
    {
        if (!File.Exists(path))
            throw new InvalidOperationException($"не найден реестр связей: {path}");

        var json = File.ReadAllText(path, Encoding.UTF8);
        return JsonSerializer.Deserialize<CrosslinksRegistryDto>(json, Options)
            ?? throw new InvalidOperationException($"реестр связей пуст: {path}");
    }
}

public sealed record CrosslinksRepositoryDto
{
    [JsonPropertyName("url")]
    public string Url { get; init; } = "";
}

public sealed record CrosslinksLinkDto
{
    [JsonPropertyName("consumer")]
    public string Consumer { get; init; } = "";

    [JsonPropertyName("dependency")]
    public string Dependency { get; init; } = "";
}
