using System.Text.RegularExpressions;
using ExportGithub.Features.Export.Dto;

namespace ExportGithub.Features.Export;

/// <summary>Находка сканера: файл, строка, правило и фрагмент строки.</summary>
public sealed record ContentFinding(string File, int Line, string Rule, string Fragment);

/// <summary>
/// Скан текстовых файлов экспорта: личные маркеры стоп-листа, секреты по шаблонам и домашние пути.
/// Вендорные подпроекты из `stoplistExcludePaths` не сканируются осознанно.
/// </summary>
public sealed class ContentScanner(ExportManifestDto manifest)
{
    static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".mdr", ".txt", ".cs", ".csproj", ".props", ".targets", ".slnx", ".json", ".yml", ".yaml",
        ".cmd", ".ps1", ".psm1", ".sh", ".bat", ".editorconfig", ".gitattributes", ".gitignore",
        ".xml", ".html", ".css", ".js", ".razor",
    };

    static readonly (string Rule, Regex Pattern)[] Patterns =
    [
        ("private-key", new Regex(@"-----BEGIN (RSA |EC |OPENSSH )?PRIVATE KEY-----", RegexOptions.Compiled)),
        ("github-token", new Regex(@"\b(ghp_|github_pat_|gho_|ghu_|ghs_|ghr_)[A-Za-z0-9_]{20,}", RegexOptions.Compiled)),
        ("openai-key", new Regex(@"\bsk-[A-Za-z0-9]{20,}", RegexOptions.Compiled)),
        ("aws-key", new Regex(@"\bAKIA[0-9A-Z]{16}\b", RegexOptions.Compiled)),
        ("bearer", new Regex(@"\bBearer\s+[A-Za-z0-9._\-]{20,}", RegexOptions.Compiled)),
        ("secret-assignment", new Regex(
            "(?i)\\b(password|passwd|api[_-]?key|secret|token)\\s*[:=]\\s*[\"']?[A-Za-z0-9_\\-]{12,}",
            RegexOptions.Compiled)),
        ("home-path", new Regex(@"(?i)\b[A-Za-z]:\\Users\\[^\\\s]+", RegexOptions.Compiled)),
        ("unix-home", new Regex(@"/(home|Users)/[^/\s]+/", RegexOptions.Compiled)),
    ];

    public IReadOnlyList<ContentFinding> Scan(string root, Stoplist stoplist)
    {
        var findings = new List<ContentFinding>();
        foreach (var file in TextFiles(root))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (IsExcluded(relative))
                continue;

            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                foreach (var (rule, pattern) in Patterns)
                {
                    if (pattern.IsMatch(lines[i]))
                        findings.Add(new ContentFinding(relative, i + 1, rule, Fragment(lines[i])));
                }

                foreach (var term in stoplist.Terms)
                {
                    if (term.Length > 0 && lines[i].Contains(term, StringComparison.OrdinalIgnoreCase))
                        findings.Add(new ContentFinding(relative, i + 1, "stoplist", Fragment(lines[i])));
                }
            }
        }

        return findings;
    }

    bool IsExcluded(string relativePath)
        => manifest.StoplistExcludePaths.Any(excluded => PathFilter.Normalize(relativePath)
            .StartsWith(PathFilter.Normalize(excluded) + "/", StringComparison.OrdinalIgnoreCase));

    static IEnumerable<string> TextFiles(string root)
        => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(file => TextExtensions.Contains(Path.GetExtension(file)));

    static string Fragment(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Length <= 160 ? trimmed : trimmed[..160] + "…";
    }
}
