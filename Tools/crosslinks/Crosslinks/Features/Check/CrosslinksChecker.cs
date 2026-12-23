using Tools.Common.Text;

namespace Crosslinks.Features.Check;

/// <summary>Обходит пары реестра: пути репозиториев, последние версии, README EN и RU.</summary>
public sealed class CrosslinksChecker
{
    public async Task<CrosslinksResult> CheckAsync(
        CrosslinksRegistry registry,
        string currentRepoRoot,
        string clonesRoot,
        CancellationToken cancellationToken)
    {
        var root = Path.GetFullPath(currentRepoRoot);
        var clones = Path.GetFullPath(clonesRoot);
        if (!Directory.Exists(clones))
            throw new InvalidOperationException($"не найден каталог клонов: {clones}");

        var repositoryPaths = ResolveRepositories(registry, root, clones);
        var readmeCache = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var reportedReadmeCounts = new HashSet<string>(StringComparer.Ordinal);
        var versionCache = new Dictionary<string, string>(StringComparer.Ordinal);
        var findings = new List<CrosslinkFinding>();

        foreach (var link in registry.Links)
        {
            var consumerPath = repositoryPaths[link.Consumer];
            var dependencyPath = repositoryPaths[link.Dependency];
            var dependencyUrl = registry.Url(link.Dependency);
            var consumerUrl = registry.Url(link.Consumer);

            var dependencyVersion = versionCache.TryGetValue(link.Dependency, out var cached)
                ? cached
                : versionCache[link.Dependency] = await GitTags.LatestVersionAsync(dependencyPath, cancellationToken);

            var consumerReadmes = Readmes(consumerPath, readmeCache);
            ReportReadmeCount(link, link.Consumer, consumerPath, consumerReadmes, reportedReadmeCounts, findings);
            foreach (var readme in consumerReadmes)
            {
                var (text, _) = Utf8TextFile.Read(readme);
                foreach (var problem in LinkChecker.CheckConsumer(text, link.Dependency, dependencyUrl, dependencyVersion))
                    findings.Add(ToFinding(link, link.Consumer, consumerPath, readme, problem));
            }

            var dependencyReadmes = Readmes(dependencyPath, readmeCache);
            ReportReadmeCount(link, link.Dependency, dependencyPath, dependencyReadmes, reportedReadmeCounts, findings);
            foreach (var readme in dependencyReadmes)
            {
                var (text, _) = Utf8TextFile.Read(readme);
                var russian = ReadmeFiles.IsRussian(readme, dependencyReadmes);
                foreach (var problem in LinkChecker.CheckDependency(text, link.Consumer, consumerUrl, russian))
                    findings.Add(ToFinding(link, link.Dependency, dependencyPath, readme, problem));
            }
        }

        return new CrosslinksResult(root, registry.Links, findings);
    }

    static Dictionary<string, string> ResolveRepositories(
        CrosslinksRegistry registry,
        string currentRepoRoot,
        string clonesRoot)
    {
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in registry.Repositories.Keys)
        {
            var path = string.Equals(name, registry.Current, StringComparison.Ordinal)
                ? currentRepoRoot
                : Path.Combine(clonesRoot, name);
            if (!Directory.Exists(path))
                throw new InvalidOperationException($"не найден клон {name}: {path}");
            paths.Add(name, path);
        }

        return paths;
    }

    static IReadOnlyList<string> Readmes(string repositoryPath, Dictionary<string, IReadOnlyList<string>> cache)
    {
        if (cache.TryGetValue(repositoryPath, out var cached))
            return cached;

        var files = ReadmeFiles.Enumerate(repositoryPath);
        if (files.Count == 0)
            throw new InvalidOperationException($"в {repositoryPath} не найден README*.md");

        cache[repositoryPath] = files;
        return files;
    }

    static void ReportReadmeCount(
        RepositoryLink link,
        string repository,
        string repositoryPath,
        IReadOnlyList<string> readmes,
        HashSet<string> reported,
        List<CrosslinkFinding> findings)
    {
        if (readmes.Count >= ReadmeFiles.RequiredCount || !reported.Add(repository))
            return;

        findings.Add(new CrosslinkFinding(
            link.Consumer,
            link.Dependency,
            repository,
            null,
            null,
            $"README: нужны два файла (EN и RU), найден {readmes.Count} в {repositoryPath}"));
    }

    static CrosslinkFinding ToFinding(
        RepositoryLink link,
        string repository,
        string repositoryPath,
        string readmePath,
        ReadmeProblem problem)
        => new(
            link.Consumer,
            link.Dependency,
            repository,
            Path.GetRelativePath(repositoryPath, readmePath).Replace('\\', '/'),
            problem.Line,
            problem.Message);
}
