using System.Text;
using Status.Features.Report;
using TUnit.Assertions;
using TUnit.Core;

namespace Status.Tests;

public sealed class StatusCollectorTests
{
    static readonly IssuesStatusDto Issues = new(
        "dev",
        "issue/199-test",
        10,
        12,
        true,
        [
            new IssueGroupDto(199, 0, "-", false, false, false, ["199. Task.md"]),
            new IssueGroupDto(198, 3, "2026-10-22", true, false, true, ["198. Task.md"]),
        ],
        []);

    static readonly WorktreeStatusDto Worktrees = new(
        "D:\\repo",
        "dev",
        "D:\\repo worktrees",
        "D:\\repo",
        [],
        [],
        [],
        false,
        "прокси не отвечает",
        ["дерево задачи 181 отстало от dev на 7 коммит(ов)"]);

    [Test]
    public async Task Collects_counter_commits_worktree_and_serena_warnings()
    {
        var warnings = StatusCollector.BuildWarnings(Issues, Worktrees);

        await Assert.That(warnings.Count).IsEqualTo(4);
        await Assert.That(warnings[0]).Contains("counter sync");
        await Assert.That(warnings[1]).Contains("задача 199");
        await Assert.That(warnings[2]).Contains("отстало");
        await Assert.That(warnings[3]).Contains("Serena недоступна");
    }

    [Test]
    public async Task ParseProxy_HttpWithPortAndRoot()
    {
        var proxy = StatusCollector.ParseProxy(
            3472,
            @"""D:\repo\Tools\serena-proxy\bin\Release\net10.0\serena-proxy.exe"" --transport http --port 9121 --root D:\repo",
            @"D:\repo\Tools\serena-proxy\bin\Release\net10.0\serena-proxy.exe");

        await Assert.That(proxy!.Pid).IsEqualTo(3472);
        await Assert.That(proxy.Transport).IsEqualTo("http");
        await Assert.That(proxy.Port).IsEqualTo(9121);
        await Assert.That(proxy.Root).IsEqualTo(@"D:\repo");
        await Assert.That(proxy.Exe).Contains("serena-proxy.exe");
    }

    [Test]
    public async Task ParseProxy_StdioWithoutPort()
    {
        var proxy = StatusCollector.ParseProxy(100, "serena-proxy.exe", null);

        await Assert.That(proxy!.Transport).IsEqualTo("stdio");
        await Assert.That(proxy.Port).IsEqualTo(0);
        await Assert.That(proxy.Root).IsNull();
    }

    [Test]
    public async Task ParseProxy_ForeignCommandLine_IsNull()
    {
        await Assert.That(StatusCollector.ParseProxy(1, "dotnet build", null)).IsNull();
    }

    [Test]
    public async Task Next_Action_Follows_Queue_And_Readiness()
    {
        var tree = @"D:\repo worktrees\211-infra";

        await Assert.That(StatusCollector.NextAction("In Progress", false, tree, "211-infra", "211")).Contains("работа идёт");
        await Assert.That(StatusCollector.NextAction("In Progress", true, tree, "211-infra", "211"))
            .Contains(@"review 211 --tree 211-infra");
        await Assert.That(StatusCollector.NextAction("Review", true, tree, "211-infra", "211")).Contains("accept 211 --done");
        await Assert.That(StatusCollector.NextAction("Backlog", false, null, "default", "212")).Contains("start 212");
        await Assert.That(StatusCollector.NextAction("Done", false, null, "default", "211")).Contains("закрыта");
    }

    [Test]
    public async Task Next_Action_For_Review_Without_Tree_Moves_The_File()
    {
        var next = StatusCollector.NextAction("Review", true, null, "default", "5.1");

        await Assert.That(next).Contains(@"move 5.1");
        await Assert.That(next).Contains("--to Done");
        await Assert.That(next.Contains("accept")).IsFalse();
    }

    [Test]
    public async Task No_warnings_when_everything_is_clean()
    {
        var issues = Issues with { CounterStale = false, InProgress = [] };
        var worktrees = Worktrees with { SerenaAvailable = true, Warnings = [] };

        var warnings = StatusCollector.BuildWarnings(issues, worktrees);

        await Assert.That(warnings.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Collect_passes_repo_root_to_sources()
    {
        using var repo = new TempToolRepo();
        repo.WriteTool("issues", IssuesStatusPayload);
        repo.WriteTool("worktree", WorktreeStatusPayload);

        var result = await StatusCollector.CollectAsync(
            repo.Root,
            "dev",
            Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
            CancellationToken.None);

        await Assert.That(result.Failed).IsFalse();
        await AssertCallsAsync(repo);
    }

    [Test]
    public async Task Collect_task_passes_repo_root_to_sources()
    {
        using var repo = new TempToolRepo();
        repo.WriteTool("issues", IssuesStatusPayload, IssuesFoundPayload);
        repo.WriteTool("worktree", WorktreeStatusPayload);

        var result = await StatusCollector.CollectTaskAsync(
            repo.Root,
            "dev",
            "186.3.8",
            Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
            CancellationToken.None);

        await Assert.That(result.Task).IsNotNull();
        await AssertCallsAsync(repo);
    }

    [Test]
    public async Task Collect_allows_build_for_sources()
    {
        using var repo = new TempToolRepo();
        repo.WriteTool("issues", IssuesStatusPayload);
        repo.WriteTool("worktree", WorktreeStatusPayload);

        var result = await StatusCollector.CollectAsync(
            repo.Root,
            "dev",
            Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
            CancellationToken.None);

        await Assert.That(result.Failed).IsFalse();
        await AssertBuildAllowedAsync(repo);
    }

    [Test]
    public async Task Collect_task_allows_build_for_sources()
    {
        using var repo = new TempToolRepo();
        repo.WriteTool("issues", IssuesStatusPayload, IssuesFoundPayload);
        repo.WriteTool("worktree", WorktreeStatusPayload);

        var result = await StatusCollector.CollectTaskAsync(
            repo.Root,
            "dev",
            "186.3.8",
            Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
            CancellationToken.None);

        await Assert.That(result.Task).IsNotNull();
        await AssertBuildAllowedAsync(repo);
    }

    [Test]
    public async Task Select_issue_prefers_copy_from_default_tree()
    {
        var found = new List<IssueFoundDto>
        {
            Found("10-infra", "Backlog", "Issues/Backlog/12. Bug.md"),
            Found("default", "Done", "Issues/Done/12. Bug.md"),
        };

        var issue = StatusCollector.SelectIssue(found);

        await Assert.That(issue.TreeId).IsEqualTo("default");
        await Assert.That(issue.Queue).IsEqualTo("Done");
    }

    [Test]
    public async Task Select_issue_prefers_working_copy_over_default_backlog()
    {
        var found = new List<IssueFoundDto>
        {
            Found("default", "Backlog", "Issues/Backlog/12. Bug.md"),
            Found("14-infra", "In Progress", "Issues/In Progress/12. Bug.md"),
        };

        var issue = StatusCollector.SelectIssue(found);

        await Assert.That(issue.TreeId).IsEqualTo("14-infra");
        await Assert.That(issue.Queue).IsEqualTo("In Progress");
    }

    [Test]
    public async Task Select_issue_without_default_copy_falls_back_to_queue()
    {
        var found = new List<IssueFoundDto>
        {
            Found("10-infra", "Backlog", "Issues/Backlog/12. Bug.md"),
            Found("2-build", "In Progress", "Issues/In Progress/12. Bug.md"),
        };

        var issue = StatusCollector.SelectIssue(found);

        await Assert.That(issue.Queue).IsEqualTo("In Progress");
    }

    [Test]
    public async Task Collect_task_prefers_default_tree_copy_and_lists_copies()
    {
        using var repo = new TempToolRepo();
        repo.WriteTool("issues", IssuesStatusPayload, IssuesFoundPayloadCopies);
        repo.WriteTool("worktree", WorktreeStatusPayload);

        var result = await StatusCollector.CollectTaskAsync(
            repo.Root,
            "dev",
            "12",
            Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
            CancellationToken.None);

        await Assert.That(result.Task).IsNotNull();
        await Assert.That(result.Task!.Queue).IsEqualTo("Done");
        await Assert.That(result.Task.Path).IsEqualTo("Issues/Done/12. Bug.md");
        await Assert.That(result.Task.Copies.Count).IsEqualTo(2);
        await Assert.That(result.Task.Copies[0].TreeId).IsEqualTo("default");
    }

    static IssueFoundDto Found(string treeId, string queue, string relativePath)
        => new("12", 12, treeId, queue, "Bug", "12. Bug.md", relativePath, $"D:/trees/{treeId}/{relativePath}");

    static async Task AssertCallsAsync(TempToolRepo repo)
    {
        var calls = repo.Calls();
        await Assert.That(calls.Count).IsGreaterThan(0);
        foreach (var call in calls)
        {
            await Assert.That(call.Contains("--repo", StringComparison.Ordinal)).IsTrue();
            await Assert.That(call.Contains(repo.Root, StringComparison.Ordinal)).IsTrue();
        }
    }

    /// <summary>
    /// Сводка не должна запрещать сборку источников: на свежем дереве exe `worktree` ещё нет,
    /// и `TOOLRUN_NOBUILD=1` роняет отчёт (задача 78).
    /// </summary>
    static async Task AssertBuildAllowedAsync(TempToolRepo repo)
    {
        var calls = repo.Calls();
        await Assert.That(calls.Count).IsGreaterThan(0);
        foreach (var call in calls)
            await Assert.That(call.Contains("nobuild=1", StringComparison.Ordinal)).IsFalse();
    }

    const string IssuesStatusPayload =
        """{"baseBranch":"dev","currentBranch":"dev","counter":1,"maxIssue":1,"counterStale":false,"inProgress":[],"review":[]}""";

    const string IssuesFoundPayload =
        """[{"id":"186.3.8","treeId":"default","number":186,"queue":"In Progress","category":"Bug","name":"акт","relativePath":"Issues/In Progress/186/186.3.8. Bug.md","path":"D:/repo/Issues/In Progress/186/186.3.8. Bug.md"}]""";

    const string IssuesFoundPayloadCopies =
        """[{"id":"12","treeId":"10-infra","number":12,"queue":"Backlog","category":"Bug","name":"12. Bug.md","relativePath":"Issues/Backlog/12. Bug.md","path":"D:/repo worktrees/10-infra/Issues/Backlog/12. Bug.md"},{"id":"12","treeId":"default","number":12,"queue":"Done","category":"Bug","name":"12. Bug.md","relativePath":"Issues/Done/12. Bug.md","path":"D:/repo/Issues/Done/12. Bug.md"}]""";

    const string WorktreeStatusPayload =
        """{"repoRoot":"D:/repo","baseBranch":"dev","worktreesRoot":"D:/repo worktrees","defaultPath":"D:/repo","worktrees":[],"serenaInstances":[],"orphanSerena":[],"serenaAvailable":true,"serenaError":null,"warnings":[]}""";
}

/// <summary>Временный корень с поддельными `run.cmd`: пишут полученные аргументы и отдают JSON.</summary>
sealed class TempToolRepo : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    public string CallsFile { get; }

    public TempToolRepo()
    {
        Directory.CreateDirectory(Root);
        CallsFile = Path.Combine(Root, "calls.log");
    }

    public void WriteTool(string name, string statusPayload, string? findPayload = null)
    {
        var directory = Path.Combine(Root, "Tools", name);
        Directory.CreateDirectory(directory);

        var script = new StringBuilder()
            .AppendLine("@echo off")
            .AppendLine($">>\"{CallsFile}\" echo {name} nobuild=%TOOLRUN_NOBUILD% %*");
        if (findPayload is null)
        {
            script.AppendLine($"echo {statusPayload}");
        }
        else
        {
            script.AppendLine("if \"%~1\"==\"find\" goto find");
            script.AppendLine($"echo {statusPayload}");
            script.AppendLine("goto end");
            script.AppendLine(":find");
            script.AppendLine($"echo {findPayload}");
            script.AppendLine(":end");
        }

        script.AppendLine("exit /b 0");
        File.WriteAllText(Path.Combine(directory, "run.cmd"), script.ToString());
    }

    public IReadOnlyList<string> Calls()
        => File.Exists(CallsFile) ? File.ReadAllLines(CallsFile) : [];

    public void Dispose()
    {
        if (Directory.Exists(Root))
            Directory.Delete(Root, recursive: true);
    }
}
