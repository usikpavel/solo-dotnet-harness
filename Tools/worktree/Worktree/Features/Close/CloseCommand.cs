using Microsoft.Extensions.Logging;
using Tools.Common.Text;
using Worktree.Common;

namespace Worktree.Features.Close;

/// <summary>`close`: код 2 — не влито/грязно/непустой Temp, код 6 — Serena не погашена.</summary>
public static class CloseCommand
{
    public static async Task<int> ExecuteAsync(
        string repoRoot,
        string baseBranch,
        string number,
        bool force,
        bool discardTemp,
        bool keepBranch,
        bool dryRun,
        bool json,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var service = new CloseService(new GitClient(repoRoot, logger), baseBranch);

        CloseResult result;
        try
        {
            result = await service.CloseAsync(
                number, force, discardTemp, keepBranch, dryRun, cancellationToken);
        }
        catch (CloseException ex)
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
                $"merged={(result.Merged ? "yes" : "no")}{(result.Forced ? " (forced)" : "")}",
                $"serena={(result.DryRun ? "would-stop" : result.SerenaStopped ? "stopped" : "skipped")}",
                $"branch-deleted={(result.BranchDeleted ? "yes" : "no")}",
                $"temp={(result.DiscardedTemp.Count > 0 ? $"discarded:{result.DiscardedTemp.Count}" : "kept")}",
            };

            if (result.DryRun)
            {
                lines.AddRange(result.Actions.Select(action => $"  would: {action}"));
            }

            lines.AddRange(result.Warnings.Select(warning => $"warning: {warning}"));
            ConsoleOutput.Write(ConsoleOutput.Lines(lines));
        }

        return 0;
    }
}
