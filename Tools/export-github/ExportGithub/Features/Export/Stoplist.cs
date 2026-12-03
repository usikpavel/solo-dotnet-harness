using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ExportGithub.Features.Export;

/// <summary>Личный стоп-лист: подстроки, которых не должно быть в публичном экспорте.</summary>
public sealed record Stoplist
{
    [JsonPropertyName("terms")]
    public IReadOnlyList<string> Terms { get; init; } = [];

    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static Stoplist Load(string path)
    {
        if (!File.Exists(path))
            throw new InvalidOperationException(
                $"не найден стоп-лист: {path}; скопируйте stoplist.example.json в stoplist.Local.json или задайте --stoplist");

        var json = File.ReadAllText(path, Encoding.UTF8);
        return JsonSerializer.Deserialize<Stoplist>(json, Options)
            ?? throw new InvalidOperationException($"стоп-лист пуст: {path}");
    }
}
