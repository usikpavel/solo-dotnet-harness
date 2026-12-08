using System.Text.Json;

namespace HarnessUpdate.Features.Update;

/// <summary>Настройки проекта: что не ставить и не обновлять. Файл необязателен.</summary>
public sealed record ProjectConfig(
    IReadOnlySet<string> ExcludeTools,
    IReadOnlySet<string> ExcludeSkills,
    IReadOnlySet<string> ExcludeRules)
{
    public static ProjectConfig Empty { get; } = new(
        new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    public static ProjectConfig Load(string projectRoot)
    {
        var path = Path.Combine(projectRoot, ".solodotnetharness", "project.json");
        if (!File.Exists(path))
            return Empty;

        var dto = JsonSerializer.Deserialize<ConfigDto>(File.ReadAllText(path), JsonOptions) ?? new ConfigDto();
        return new ProjectConfig(
            Set(dto.ExcludeTools),
            Set(dto.ExcludeSkills),
            Set(dto.ExcludeRules));
    }

    static HashSet<string> Set(IEnumerable<string>? values)
        => new(values ?? [], StringComparer.OrdinalIgnoreCase);

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    sealed class ConfigDto
    {
        public List<string>? ExcludeTools { get; set; }

        public List<string>? ExcludeSkills { get; set; }

        public List<string>? ExcludeRules { get; set; }
    }
}
