using Microsoft.Extensions.Logging;
using Tools.Common.Text;
using Worktree.Common;
using Worktree.Features.Start;

namespace Worktree.Features.Sync;

/// <summary>
/// `sync`: код 2 — дерево грязное, незавершённый merge или конфликт; код 5 — сборка упала
/// не только на COM-проектах.
/// </summary>
public static class SyncCommand
{
    public static async Task<int> ExecuteAsync(
        string repoRoot,
        string baseBranch,
        string? number,
        string? path,
        bool abort,
        bool noBuild,
        bool json,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var service = new SyncService(new GitClient(repoRoot, logger), baseBranch);

        SyncResult result;
        try
        {
            result = await service.SyncAsync(number, path, abort, noBuild, cancellationToken);
        }
        catch (SyncException ex)
        {
            Console.Error.WriteLine($"worktree: {ex.Message}");
            return ex.Code;
        }

        if (json)
        {
            Console.WriteLine(JsonOutput.Serialize(result));
        }
        else
        {
            var lines = new List<string>
            {
                $"path={result.Path}",
                $"branch={result.Branch}",
                $"base={result.BaseBranch}",
                $"ahead={result.Ahead} behind={result.Behind}",
                $"merge={(result.Aborted ? "aborted" : result.Merged ? "merged" : "already-up-to-date")}",
                $"build={BuildStatusText.ToText(result.Build.Status)}",
            };

            lines.AddRange(result.Build.Errors.Select(error => $"  {error}"));
            ConsoleOutput.Write(ConsoleOutput.Lines(lines));
        }

        return result.Build.Status == BuildStatus.Failed ? 5 : 0;
    }
}
