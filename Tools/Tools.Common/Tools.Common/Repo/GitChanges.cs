using Tools.Common.Commands;

namespace Tools.Common.Repo;

/// <summary>
/// Изменённые файлы относительно базы: коммиты ветки (`base...HEAD`), рабочая копия и неотслеживаемые.
/// Только существующие файлы — удалённые проверять нечем. Общий помощник для инструментов,
/// у которых есть режим «только изменённое» (check, md links).
/// </summary>
public static class GitChanges
{
    public static async Task<IReadOnlyList<string>> ChangedFilesAsync(
        string repoRoot,
        string baseBranch,
        CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<string>();

        foreach (var arguments in new[]
                 {
                     new[] { "-C", repoRoot, "diff", "--name-only", "--diff-filter=ACMR", $"{baseBranch}...HEAD" },
                     new[] { "-C", repoRoot, "diff", "--name-only", "--diff-filter=ACMR" },
                     new[] { "-C", repoRoot, "ls-files", "--others", "--exclude-standard" },
                 })
        {
            var result = await CommandRunner.RunAsync("git", arguments, repoRoot, cancellationToken);
            if (!result.Succeeded)
                continue;

            foreach (var line in result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var relative = line.Trim();
                var full = Path.Combine(repoRoot, relative);
                if (relative.Length > 0 && File.Exists(full) && seen.Add(full))
                    files.Add(full);
            }
        }

        return files;
    }
}
