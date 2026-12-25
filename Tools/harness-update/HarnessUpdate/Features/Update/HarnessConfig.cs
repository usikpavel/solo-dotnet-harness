using System.Text.Json;

namespace HarnessUpdate.Features.Update;

/// <summary>Режим звука завершения ответа из harness.json.</summary>
public enum SoundMode
{
    Agent,
    Hook,
    Off,
}

/// <summary>Настройки проекта из .solodotnetharness/harness.json, которые читает harness-update.</summary>
public sealed record HarnessConfig(SoundMode? Sound)
{
    public static HarnessConfig Load(string projectRoot)
    {
        var path = Path.Combine(projectRoot, ".solodotnetharness", "harness.json");
        if (!File.Exists(path))
            return new HarnessConfig((SoundMode?)null);

        try
        {
            using var document = JsonDocument.Parse(
                File.ReadAllText(path),
                new JsonDocumentOptions
                {
                    CommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true,
                });
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("sound", out var sound)
                || sound.ValueKind != JsonValueKind.String)
            {
                return new HarnessConfig((SoundMode?)null);
            }

            return sound.GetString()?.Trim().ToLowerInvariant() switch
            {
                "hook" => new HarnessConfig(SoundMode.Hook),
                "agent" => new HarnessConfig(SoundMode.Agent),
                "off" => new HarnessConfig(SoundMode.Off),
                _ => new HarnessConfig((SoundMode?)null),
            };
        }
        catch (JsonException)
        {
            return new HarnessConfig((SoundMode?)null);
        }
    }
}
