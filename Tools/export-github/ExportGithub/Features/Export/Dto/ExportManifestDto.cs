using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ExportGithub.Features.Export.Dto;

/// <summary>
/// Манифест публикуемого дерева: что не входит в экспорт, какие очереди чистить и какие строки
/// индексов убирать вместе с исключёнными документами. Один файл на весь список исключений.
/// </summary>
public sealed record ExportManifestDto
{
    [JsonPropertyName("excludeDirectoryNames")]
    public IReadOnlyList<string> ExcludeDirectoryNames { get; init; } = [];

    [JsonPropertyName("excludeFilePatterns")]
    public IReadOnlyList<string> ExcludeFilePatterns { get; init; } = [];

    [JsonPropertyName("excludePaths")]
    public IReadOnlyList<string> ExcludePaths { get; init; } = [];

    [JsonPropertyName("issueQueues")]
    public IReadOnlyList<string> IssueQueues { get; init; } = [];

    [JsonPropertyName("indexFiles")]
    public IReadOnlyList<string> IndexFiles { get; init; } = [];

    [JsonPropertyName("indexLineMarkers")]
    public IReadOnlyList<string> IndexLineMarkers { get; init; } = [];

    [JsonPropertyName("stoplistExcludePaths")]
    public IReadOnlyList<string> StoplistExcludePaths { get; init; } = [];

    [JsonPropertyName("requiredFiles")]
    public IReadOnlyList<string> RequiredFiles { get; init; } = [];

    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static ExportManifestDto Load(string path)
    {
        if (!File.Exists(path))
            throw new InvalidOperationException($"не найден манифест экспорта: {path}");

        var json = File.ReadAllText(path, Encoding.UTF8);
        return JsonSerializer.Deserialize<ExportManifestDto>(json, Options)
            ?? throw new InvalidOperationException($"манифест пуст: {path}");
    }
}
