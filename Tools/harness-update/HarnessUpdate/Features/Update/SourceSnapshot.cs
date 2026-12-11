using System.IO.Compression;

namespace HarnessUpdate.Features.Update;

/// <summary>Снимок харнесса: каталог или zip-архив, например архив GitHub Release.</summary>
public sealed class SourceSnapshot : IDisposable
{
    readonly string? temporaryRoot;

    SourceSnapshot(string root, string origin, string? temporaryRoot)
    {
        Root = root;
        Origin = origin;
        this.temporaryRoot = temporaryRoot;
    }

    /// <summary>Каталог, из которого читаются компоненты.</summary>
    public string Root { get; }

    /// <summary>Путь, который указал пользователь: каталог или архив.</summary>
    public string Origin { get; }

    public static SourceSnapshot Open(string source)
    {
        var full = Path.GetFullPath(source);
        if (Directory.Exists(full))
            return new SourceSnapshot(full, full, null);

        if (!File.Exists(full))
            throw new InvalidOperationException($"нет каталога или архива source: {full}");

        if (!string.Equals(Path.GetExtension(full), ".zip", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"source должен быть каталогом или zip-архивом: {full}");

        var temporary = Path.Combine(Path.GetTempPath(), $"harness-update-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temporary);
        try
        {
            ZipFile.ExtractToDirectory(full, temporary);
            return new SourceSnapshot(FindRoot(temporary), full, temporary);
        }
        catch
        {
            Directory.Delete(temporary, recursive: true);
            throw;
        }
    }

    /// <summary>Архив GitHub содержит один каталог версии; обычный каталог снимка — без него.</summary>
    static string FindRoot(string directory)
    {
        var entries = Directory.GetFileSystemEntries(directory);
        if (entries.Length == 1 && Directory.Exists(entries[0]))
        {
            var candidate = entries[0];
            if (Directory.Exists(Path.Combine(candidate, "Tools"))
                || File.Exists(Path.Combine(candidate, "AGENTS.md"))
                || File.Exists(Path.Combine(candidate, ".solodotnetharness", "harness.json")))
                return candidate;
        }

        return directory;
    }

    public void Dispose()
    {
        if (temporaryRoot is not null && Directory.Exists(temporaryRoot))
            Directory.Delete(temporaryRoot, recursive: true);
    }
}
