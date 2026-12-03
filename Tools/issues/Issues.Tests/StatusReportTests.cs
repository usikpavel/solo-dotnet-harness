using Issues.Features.Status;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

public sealed class StatusReportTests
{
    [Test]
    public async Task Formats_In_Progress_And_Review()
    {
        var file = new IssueFile(112, "112. Task.md", "112. Task.md", "0112", 0, 9, "2026-09-23", true, false);
        var group = new IssueGroup(112, new[] { file }, 0, 9, "2026-09-23", true, false);
        var reviewFile = new IssueFile(103, "103. Task.md", "103. Task.md", "0103", 0, 2, "2026-09-20", true, true);
        var reviewGroup = new IssueGroup(103, new[] { reviewFile }, 0, 2, "2026-09-20", true, true);

        var text = StatusReport.Build(
            "master",
            "issue/112-feature",
            new[] { group },
            new[] { reviewFile },
            new[] { reviewGroup },
            145,
            145);

        await Assert.That(text).Contains("== Issues status (base: master, branch: issue/112-feature) ==");
        await Assert.That(text).Contains("112  commits=9   last=2026-09-23");
        await Assert.That(text).Contains("[Review] 1 file(s) in 1 task(s)");
        await Assert.That(text).Contains("branch is already in master");
        await Assert.That(text).Contains("summary: 1 task(s) / 1 file(s)");
        await Assert.That(text).Contains("counter ok");
    }

    [Test]
    public async Task Strict_failures_list_marked_files()
    {
        var file = new IssueFile(112, "112. Task.md", "112. Task.md", "0112", 0, 9, "2026-09-23", true, false, true);
        var failures = StatusReport.StrictFailures(new[] { file });
        var text = StatusReport.BuildStrictFailures(failures);

        await Assert.That(failures.Count).IsEqualTo(1);
        await Assert.That(text).Contains("112. Task.md");
        await Assert.That(text).Contains("[готово к ревью]");
    }

    [Test]
    public async Task Strict_failures_explain_work_done_without_marker()
    {
        var file = new IssueFile(
            112, "112.3.1. Sub.md", "186/112.3.1. Sub.md", "0112.0003.0001", 3, 9, "2026-09-23", true, false, false, true);

        var text = StatusReport.BuildStrictFailures(StatusReport.StrictFailures(new[] { file }));

        await Assert.That(text).Contains("186/112.3.1. Sub.md");
        await Assert.That(text).Contains("сказано «сделано»");
    }

    [Test]
    public async Task Reports_Stale_Counter()
    {
        var text = StatusReport.Build("master", "master", [], [], [], 10, 12);
        await Assert.That(text).Contains("STALE, run Tools\\issues\\run.cmd counter sync");
    }
}
