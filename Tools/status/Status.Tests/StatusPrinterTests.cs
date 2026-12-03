using Status.Features.Report;
using TUnit.Assertions;
using TUnit.Core;

namespace Status.Tests;

public sealed class StatusPrinterTests
{
    [Test]
    public async Task Text_Report_Contains_Queues_Trees_Proxy_Serena_And_Warnings()
    {
        var text = StatusPrinter.Render(Report());

        await Assert.That(text).Contains("status (repo: D:\\repo, base: dev)");
        await Assert.That(text).Contains("branch: dev");
        await Assert.That(text).Contains("  [In Progress] 186  commits=367");
        await Assert.That(text).Contains("  [Review] 181  commits=110");
        await Assert.That(text).Contains(
            "issues: In Progress 1 task(s) / 1 file(s), Review 1 task(s) / 2 file(s), counter 235 (ok)");
        await Assert.That(text).Contains("worktrees: total 1");
        await Assert.That(text).Contains("  [in-work] issue/235-tools-silent-output");
        await Assert.That(text).Contains(@"path: D:\repo worktrees\235-tools-silent-output");
        await Assert.That(text).Contains("proxy: 1");
        await Assert.That(text).Contains("    exe: D:\\repo\\Tools\\serena-proxy\\serena-proxy.exe");
        await Assert.That(text).Contains("serena: 1 instance(s), orphan 0");
        await Assert.That(text).Contains("warnings: 1");
        await Assert.That(text).Contains("  warning: дерево задачи 181 отстало");
    }

    [Test]
    public async Task Text_Report_Says_None_When_No_Warnings()
    {
        var report = Report() with { Warnings = [] };

        var text = StatusPrinter.Render(report);

        await Assert.That(text).Contains("warnings: none");
    }

    [Test]
    public async Task Task_Report_Contains_Next_Action()
    {
        var task = new TaskStatusDto(
            "235",
            "In Progress",
            @"D:\repo worktrees\235-tools-silent-output",
            "235-tools-silent-output",
            "issue/235-tools-silent-output",
            Ahead: 1,
            Behind: 0,
            Merged: false,
            Ready: false,
            Copies:
            [
                new TaskCopyDto(
                    "default", "In Progress", @"D:\repo worktrees\235-tools-silent-output\Issues\In Progress\235. Task.md"),
            ],
            Next: "работа идёт: Tools\\worktree\\run.cmd sync 235");

        var text = StatusPrinter.RenderTask(task);

        await Assert.That(text).Contains("task: 235");
        await Assert.That(text).Contains("tree: 235-tools-silent-output");
        await Assert.That(text).Contains("ahead: 1  behind: 0");
        await Assert.That(text).Contains("next: работа идёт");
    }

    [Test]
    public async Task Task_Report_Lists_Copies_When_Several()
    {
        var task = new TaskStatusDto(
            "12",
            "Done",
            "Issues/Done/12. Bug.md",
            null,
            null,
            null,
            null,
            false,
            false,
            [
                new TaskCopyDto("default", "Done", @"D:\repo\Issues\Done\12. Bug.md"),
                new TaskCopyDto("10-infra", "Backlog", @"D:\repo worktrees\10-infra\Issues\Backlog\12. Bug.md"),
            ],
            "задача закрыта");

        var text = StatusPrinter.RenderTask(task);

        await Assert.That(text).Contains("copies: 2");
        await Assert.That(text).Contains("[Done] D:\\repo\\Issues\\Done\\12. Bug.md");
        await Assert.That(text).Contains("[Backlog] D:\\repo worktrees\\10-infra");
        await Assert.That(text).Contains("(основное дерево)");
    }

    [Test]
    public async Task Task_Report_Warns_When_No_Default_Copy()
    {
        var task = new TaskStatusDto(
            "12",
            "Backlog",
            "Issues/Backlog/12. Bug.md",
            null,
            null,
            null,
            null,
            false,
            false,
            [
                new TaskCopyDto("10-infra", "Backlog", @"D:\tree10\Issues\Backlog\12. Bug.md"),
                new TaskCopyDto("2-build", "Backlog", @"D:\tree2\Issues\Backlog\12. Bug.md"),
            ],
            "взять в работу");

        var text = StatusPrinter.RenderTask(task);

        await Assert.That(text).Contains("warning: копии в основном дереве нет");
    }

    [Test]
    public async Task Task_Report_Warns_When_Default_Copy_Is_Stale()
    {
        var task = new TaskStatusDto(
            "12",
            "In Progress",
            "Issues/In Progress/12. Bug.md",
            null,
            null,
            null,
            null,
            false,
            false,
            [
                new TaskCopyDto("14-infra", "In Progress", @"D:\tree14\Issues\In Progress\12. Bug.md"),
                new TaskCopyDto("default", "Backlog", @"D:\repo\Issues\Backlog\12. Bug.md"),
            ],
            "работа идёт");

        var text = StatusPrinter.RenderTask(task);

        await Assert.That(text).Contains("копия основного дерева отстаёт");
    }

    private static StatusReport Report()
    {
        var issues = new IssuesStatusDto(
            "dev",
            "dev",
            235,
            235,
            CounterStale: false,
            InProgress: [new IssueGroupDto(186, 367, "2026-11-17", true, false, false, ["186. Task.md"])],
            Review: [new IssueGroupDto(181, 110, "2026-10-29", true, true, false, ["181. Task.md", "181.1. Sub.md"])]);

        var worktrees = new WorktreeStatusDto(
            @"D:\repo",
            "dev",
            @"D:\repo worktrees",
            @"D:\repo",
            [
                new WorktreeDto(@"D:\repo", "dev", true, null, null, 0, 10, 1024, null, null, "default"),
                new WorktreeDto(
                    @"D:\repo worktrees\235-tools-silent-output",
                    "issue/235-tools-silent-output",
                    false,
                    1,
                    0,
                    0,
                    2,
                    2048,
                    235,
                    null,
                    "in-work"),
            ],
            [new SerenaDto(9122, 1, 80, true, @"D:\repo")],
            [],
            SerenaAvailable: true,
            SerenaError: null,
            Warnings: []);

        return new StatusReport(
            @"D:\repo",
            "dev",
            "dev",
            issues,
            worktrees,
            [new ProxyDto(7428, "http", 9121, @"D:\repo", @"D:\repo\Tools\serena-proxy\serena-proxy.exe")],
            ["дерево задачи 181 отстало от dev на 7 коммит(ов)"]);
    }
}
