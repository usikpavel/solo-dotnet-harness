namespace Uml.Features.Distribution;

/// <summary>
/// Закреплённая сборка PlantUML из `plantuml.version`: версия, адрес архива и SHA-256.
/// Версию поднимаем руками и вместе с хешем — «свежая сама собой» сборка сломала бы воспроизводимость.
/// </summary>
public sealed record PlantUmlRelease(string Version, string Url, string Sha256)
{
    public static PlantUmlRelease Read(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"нет файла версии: {path}");

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;

            var separator = line.IndexOf('=');
            if (separator <= 0)
                throw new InvalidOperationException($"строка без '=' в {path}: {line}");

            values[line[..separator].Trim()] = line[(separator + 1)..].Trim();
        }

        var release = new PlantUmlRelease(
            Required(values, path, "version"),
            Required(values, path, "url"),
            Required(values, path, "sha256").ToLowerInvariant());

        if (release.Sha256.Length != 64 || !release.Sha256.All(Uri.IsHexDigit))
            throw new InvalidOperationException($"в {path} sha256 не похож на SHA-256: {release.Sha256}");

        return release;
    }

    static string Required(IReadOnlyDictionary<string, string> values, string path, string key)
        => values.TryGetValue(key, out var value) && value.Length > 0
            ? value
            : throw new InvalidOperationException($"в {path} нет '{key}'");
}
