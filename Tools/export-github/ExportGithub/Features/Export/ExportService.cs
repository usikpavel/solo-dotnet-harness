using ExportGithub.Features.Export.Dto;
using ExportGithub.Features.Verify;
using Microsoft.Extensions.Logging;

namespace ExportGithub.Features.Export;

/// <summary>
/// Экспорт публичного дерева: клон ref без истории, фильтр по манифесту, пустые очереди Issues,
/// проверки предусловий и новый репозиторий с одним коммитом. Push не выполняется.
/// </summary>
public sealed class ExportService(ILogger logger)
{
    public async Task<ExportResult> RunAsync(ExportOptions options, CancellationToken cancellationToken)
    {
        var repoRoot = Path.GetFullPath(options.RepoRoot);
        var outPath = Path.GetFullPath(options.OutPath);
        EnsurePaths(repoRoot, outPath);

        var manifest = ExportManifestDto.Load(options.ManifestPath);
        var stoplist = Stoplist.Load(options.StoplistPath);
        var git = new GitClient(repoRoot);
        var sourceCommit = await git.ResolveCommitAsync(options.Ref, cancellationToken);
        logger.LogInformation("export: ref {Ref} -> {Commit}", options.Ref, sourceCommit);

        if (Directory.Exists(outPath) || File.Exists(outPath))
        {
            if (!options.Force)
                throw new InvalidOperationException($"каталог уже существует: {outPath}; --force перезапишет");

            DeleteDirectory(outPath);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
        await git.CloneAsync(options.Ref, outPath, cancellationToken);
        DeleteDirectory(Path.Combine(outPath, ".git"));

        var excluded = ApplyFilter(outPath, new PathFilter(manifest));
        foreach (var index in manifest.IndexFiles)
            IndexCleaner.RemoveItems(Path.Combine(outPath, index), manifest.IndexLineMarkers);

        IssuesCleaner.Clean(outPath, manifest.IssueQueues);
        var files = CountFiles(outPath);

        var findings = new ContentScanner(manifest).Scan(outPath, stoplist);
        var problems = Preconditions.Check(outPath, manifest, findings);
        logger.LogInformation(
            "export: файлов {Files}, исключено {Excluded}, находок {Findings}",
            CountFiles(outPath), excluded, findings.Count);

        string? initialCommit = null;
        IReadOnlyList<VerificationOutcome> checks = [];
        if (problems.Count == 0)
        {
            var (commit, commitCount, clean) = await git.InitializeAsync(outPath, options.Author, cancellationToken);
            initialCommit = commit;
            if (commitCount != 1)
                problems = [$"в экспорте {commitCount} коммитов вместо одного"];
            else if (!clean)
                problems = ["рабочее дерево экспорта не чистое после начального коммита"];
        }

        if (problems.Count == 0 && options.RunChecks)
            checks = await new VerificationRunner(logger).RunAsync(outPath, cancellationToken);

        var result = new ExportResult(
            options.Ref,
            sourceCommit,
            initialCommit,
            outPath,
            outPath + ".export-report.txt",
            files,
            excluded,
            stoplist.Terms.Count,
            problems,
            checks);
        ExportReport.Write(result);
        return result;
    }

    static void EnsurePaths(string repoRoot, string outPath)
    {
        if (string.Equals(repoRoot.TrimEnd(Path.DirectorySeparatorChar), outPath.TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("каталог экспорта совпадает с репозиторием");

        if (IsUnder(outPath, repoRoot))
            throw new InvalidOperationException("каталог экспорта не должен быть внутри репозитория");

        if (IsUnder(repoRoot, outPath))
            throw new InvalidOperationException("каталог экспорта не должен содержать репозиторий");
    }

    static bool IsUnder(string path, string root)
        => path.StartsWith(
            root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    static int ApplyFilter(string root, PathFilter filter)
    {
        var excluded = 0;
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToList())
        {
            var relative = Path.GetRelativePath(root, file);
            if (!filter.IsExcluded(relative))
                continue;

            File.SetAttributes(file, FileAttributes.Normal);
            File.Delete(file);
            excluded++;
        }

        RemoveEmptyDirectories(root);
        return excluded;
    }

    static void RemoveEmptyDirectories(string root)
    {
        foreach (var directory in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories)
                     .OrderByDescending(path => path.Length))
        {
            if (!Directory.EnumerateFileSystemEntries(directory).Any())
                Directory.Delete(directory);
        }
    }

    static int CountFiles(string root)
        => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Count();

    static void DeleteDirectory(string path)
    {
        if (!Directory.Exists(path))
            return;

        foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);

        Directory.Delete(path, recursive: true);
    }
}
