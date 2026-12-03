using Issues.Features.Status;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

[NotInParallel]
public sealed class StatusIssueScannerTests
{
    [Test]
    public async Task Scans_Files_And_Computes_Flags()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var subDir = Path.Combine(root, "In Progress", "112", "112.3");
        Directory.CreateDirectory(subDir);
        File.WriteAllText(Path.Combine(root, "In Progress", "112. Task.md"), "");
        File.WriteAllText(Path.Combine(root, "In Progress", "112", "112.2. Sub.md"), "");
        File.WriteAllText(Path.Combine(root, "In Progress", "112", "112.3", "112.3.10. Sub.md"), "");

        try
        {
            var git = new GitInfo(
                new Dictionary<int, CommitStat> { [112] = new(9, "2026-09-23") },
                new[] { "issue/112-feature" },
                Array.Empty<string>(),
                "issue/112-feature");

            var files = IssueScanner.Scan(root, "In Progress", git);

            await Assert.That(files.Count).IsEqualTo(3);
            var sub = files.Single(file => file.Name.StartsWith("112.3.10.", StringComparison.Ordinal));
            await Assert.That(sub.Number).IsEqualTo(112);
            await Assert.That(sub.Sub).IsEqualTo(3);
            await Assert.That(sub.Commits).IsEqualTo(9);
            await Assert.That(sub.Last).IsEqualTo("2026-09-23");
            await Assert.That(sub.HasBranch).IsTrue();
            await Assert.That(sub.Merged).IsFalse();
            await Assert.That(sub.SortKey).IsEqualTo("0112.0003.0010");
            await Assert.That(sub.RelativePath).IsEqualTo("112/112.3/112.3.10. Sub.md");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Handles_Zero_Padded_Issue_Numbers()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "In Progress", "013"));
        File.WriteAllText(Path.Combine(root, "In Progress", "013. Task.md"), "");
        File.WriteAllText(Path.Combine(root, "In Progress", "013", "013.4. Sub.md"), "");

        try
        {
            var git = new GitInfo(
                new Dictionary<int, CommitStat>(),
                Array.Empty<string>(),
                Array.Empty<string>(),
                "master");

            var files = IssueScanner.Scan(root, "In Progress", git);
            var sub = files.Single(file => file.Name.StartsWith("013.4.", StringComparison.Ordinal));

            await Assert.That(sub.Number).IsEqualTo(13);
            await Assert.That(sub.Sub).IsEqualTo(4);
            await Assert.That(sub.SortKey).IsEqualTo("0013.0004");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Marks_file_ready_for_review_only_in_state_section()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "In Progress"));
        File.WriteAllText(
            Path.Combine(root, "In Progress", "112. Task.md"),
            "# 112. Task\n\n## Состояние работ\n\n[готово к ревью] — слайс 1\n");
        File.WriteAllText(
            Path.Combine(root, "In Progress", "113. Task.md"),
            "# 113. Task\n\nМаркер [готово к ревью] упомянут в таблице решений.\n\n## Состояние работ\n\nработа идёт\n");

        try
        {
            var git = new GitInfo(
                new Dictionary<int, CommitStat>(),
                Array.Empty<string>(),
                Array.Empty<string>(),
                "master");

            var files = IssueScanner.Scan(root, "In Progress", git);

            await Assert.That(files.Single(file => file.Number == 112).ReadyForReview).IsTrue();
            await Assert.That(files.Single(file => file.Number == 113).ReadyForReview).IsFalse();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Marks_own_done_claim_in_state_section()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "In Progress"));
        File.WriteAllText(
            Path.Combine(root, "In Progress", "112.3.1. Sub.md"),
            "# 112.3.1\n\n## Состояние работ\n\n`[факт]` 29.10.2026: сделано, коммит abc\n");
        File.WriteAllText(
            Path.Combine(root, "In Progress", "112.3.2. Sub.md"),
            "# 112.3.2\n\n## Состояние работ\n\n`[факт]` 29.10.2026: сделано частично\n");
        File.WriteAllText(
            Path.Combine(root, "In Progress", "112.3. Task.md"),
            "# 112.3\n\n## Состояние работ\n\n`[факт]` 29.10.2026, `112.3.1` сделана\n");

        try
        {
            var git = new GitInfo(
                new Dictionary<int, CommitStat>(),
                Array.Empty<string>(),
                Array.Empty<string>(),
                "master");

            var files = IssueScanner.Scan(root, "In Progress", git);

            await Assert.That(files.Single(file => file.Name.StartsWith("112.3.1.", StringComparison.Ordinal)).WorkDone).IsTrue();
            await Assert.That(files.Single(file => file.Name.StartsWith("112.3.2.", StringComparison.Ordinal)).WorkDone).IsFalse();
            await Assert.That(files.Single(file => file.Name.StartsWith("112.3. T", StringComparison.Ordinal)).WorkDone).IsFalse();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task SortKey_Pads_Each_Part()
    {
        await Assert.That(IssueScanner.SortKey("112.3.10. Sub.md")).IsEqualTo("0112.0003.0010");
    }
}
