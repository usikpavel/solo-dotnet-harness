using System.Text;
using Issues.Core.Features.Locate;
using Worktree.Common;

namespace Worktree.Features.Accept;

/// <summary>Файл задачи переехал в `Done`: путь от корня и сообщение коммита.</summary>
public sealed record DoneMoveResult(string Path, string Commit);

/// <summary>
/// `accept --done`: после merge файл задачи лежит в основном дереве в `Issues/Review`; переносим его
/// в `Issues/Done` и коммитим одним сообщением. `Done` ведёт автор — только по явному флагу.
/// </summary>
public static class DoneMover
{
    const string ReviewPrefix = "Issues/Review/";
    const string DonePrefix = "Issues/Done/";

    public static async Task<DoneMoveResult> MoveAsync(
        string repoRoot,
        GitClient git,
        IssueId id,
        CancellationToken cancellationToken)
    {
        var found = IssueLocator.Find(repoRoot, id)
            .Where(issue => string.Equals(issue.Queue, "Review", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (found.Count == 0)
        {
            throw new InvalidOperationException($"в Issues/Review нет файла задачи {id.Normalized}");
        }

        if (found.Count > 1)
        {
            throw new InvalidOperationException(
                $"файлов задачи {id.Normalized} в Issues/Review {found.Count} — разберите вручную");
        }

        var source = found[0].RelativePath.Replace('\\', '/');
        if (!source.StartsWith(ReviewPrefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"неожиданный путь файла задачи: {source}");
        }

        var target = DonePrefix + source[ReviewPrefix.Length..];
        var targetDirectory = Path.GetDirectoryName(Path.Combine(repoRoot, target.Replace('/', Path.DirectorySeparatorChar)));
        if (targetDirectory is not null)
        {
            Directory.CreateDirectory(targetDirectory);
        }

        await git.RunAsync(cancellationToken, "mv", "--", source, target);

        var message = $"{id.Normalized}: файл задачи → Done (#{id.Number})";
        var messagePath = Path.Combine(Path.GetTempPath(), $"worktree-done-{Guid.NewGuid():N}.txt");
        try
        {
            await File.WriteAllTextAsync(messagePath, message, new UTF8Encoding(false), cancellationToken);
            await git.RunAsync(cancellationToken, "commit", "-q", "-F", messagePath, "--", source, target);
        }
        finally
        {
            try
            {
                File.Delete(messagePath);
            }
            catch (IOException)
            {
                // Временный файл сообщения: не удалился — не повод валить операцию.
            }
        }

        return new DoneMoveResult(target, message);
    }
}
