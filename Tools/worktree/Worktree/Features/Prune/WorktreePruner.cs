using Worktree.Common;
using Worktree.Features.Status;

namespace Worktree.Features.Prune;

/// <summary>
/// Уборка мёртвых записей: дерево сняли руками, а `git worktree list` продолжает его показывать.
/// `git worktree prune` убирает только записи; каталоги и ветки не трогает.
/// </summary>
public sealed class WorktreePruner(GitClient git, string baseBranch)
{
    public async Task<IReadOnlyList<WorktreeEntry>> FindMissingAsync(
        string? worktreesRoot,
        CancellationToken cancellationToken)
    {
        var snapshot = await new WorktreeScanner(git, baseBranch).ReadAsync(
            worktreesRoot, includeSerena: false, cancellationToken);

        return snapshot.Worktrees
            .Where(worktree => !worktree.IsDefault && worktree.Missing)
            .ToList();
    }

    public async Task PruneAsync(bool dryRun, CancellationToken cancellationToken)
    {
        if (dryRun)
        {
            return;
        }

        await git.RunAsync(cancellationToken, "worktree", "prune", "--verbose");
    }
}
