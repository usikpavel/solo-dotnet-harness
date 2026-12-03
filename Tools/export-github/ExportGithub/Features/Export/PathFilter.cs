using System.IO.Enumeration;
using ExportGithub.Features.Export.Dto;

namespace ExportGithub.Features.Export;

/// <summary>
/// Фильтр публикуемого дерева по манифесту. Пути — от корня репозитория, разделитель `/`;
/// совпадение по имени каталога — на любой глубине.
/// </summary>
public sealed class PathFilter(ExportManifestDto manifest)
{
    public bool IsExcluded(string relativePath)
    {
        var path = Normalize(relativePath);
        var segments = path.Split('/');
        if (segments.Any(segment => manifest.ExcludeDirectoryNames.Any(
                name => string.Equals(segment, name, StringComparison.OrdinalIgnoreCase))))
        {
            return true;
        }

        var fileName = segments[^1];
        if (manifest.ExcludeFilePatterns.Any(pattern => FileSystemName.MatchesSimpleExpression(
                pattern, fileName, ignoreCase: true)))
        {
            return true;
        }

        return manifest.ExcludePaths.Any(excluded => IsSameOrUnder(path, Normalize(excluded)));
    }

    public static string Normalize(string path) => path.Replace('\\', '/').Trim('/');

    static bool IsSameOrUnder(string path, string root)
        => string.Equals(path, root, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase);
}
