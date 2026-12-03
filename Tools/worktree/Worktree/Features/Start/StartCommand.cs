using Microsoft.Extensions.Logging;
using Tools.Common.Text;
using Worktree.Common;

namespace Worktree.Features.Start;

/// <summary>
/// `start`: печатает путь, ветку и `root` для Serena. Сборка — часть шага: инстанс Serena
/// поднимают уже после неё. Код 5 — сборка упала не только на COM-проектах.
/// </summary>
public static class StartCommand
{
    public static async Task<int> ExecuteAsync(
        string repoRoot,
        string baseBranch,
        string number,
        string? slug,
        string? branch,
        string? worktreesRoot,
        bool noBuild,
        bool json,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var service = new StartService(new GitClient(repoRoot, logger), baseBranch);

        StartResult result;
        try
        {
            result = await service.StartAsync(number, slug, branch, worktreesRoot, noBuild, cancellationToken);
        }
        catch (StartException ex)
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
                $"root={result.Root}",
                $"issue={result.IssueFile}",
                $"status={(result.Created ? "created" : "reused")}",
            };

            if (result.Behind is { } behind)
            {
                lines.Add($"behind={behind}");
                if (behind > 0)
                {
                    lines.Add(
                        $"note=дерево отстало от {baseBranch}: влейте свежий — Tools\\worktree\\run.cmd sync {number}");
                }
            }

            lines.Add($"build={BuildStatusText.ToText(result.Build.Status)}");
            lines.Add($"serena=after build, use root=\"{result.Root}\"");
            if (result.SlugAuto)
            {
                lines.Add("slug=auto (из заголовка; для новых задач передавайте --slug коротким английским: 189-issue-viewer)");
            }

            lines.AddRange(result.Build.Errors.Select(error => $"  {error}"));
            ConsoleOutput.Write(ConsoleOutput.Lines(lines));
        }

        return result.Build.Status == BuildStatus.Failed ? 5 : 0;
    }
}
