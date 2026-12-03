using Issues.Common;
using Issues.Features.Review;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

/// <summary>Сдача одной командой: маркер, перенос в Review, коммиты и проверка strict.</summary>
[NotInParallel]
public sealed class IssueReviewerTests
{
    [Test]
    public async Task Marks_Moves_And_Commits()
    {
        using var repo = CreateRepo();

        var result = IssueReviewer.Review(repo.Root, new ReviewRequest("100", "default", "слайс готов"));

        await Assert.That(result.MarkerAdded).IsTrue();
        await Assert.That(result.From).IsEqualTo("In Progress/100. Feat - example.md");
        await Assert.That(result.To).IsEqualTo("Review/100. Feat - example.md");
        await Assert.That(result.Commit).Contains("готово к ревью");
        await Assert.That(result.MoveCommit).Contains("→ Review");
        await Assert.That(result.StrictFailures.Count).IsEqualTo(0);

        var moved = Path.Combine(repo.Root, "Issues", "Review", "100. Feat - example.md");
        await Assert.That(File.ReadAllText(moved)).Contains("слайс готов");
        await Assert.That(repo.GitOutput("status", "--porcelain").Trim()).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Refuses_File_Not_In_Progress()
    {
        using var repo = CreateRepo(inProgress: false);

        var error = await Assert.That(() => IssueReviewer.Review(repo.Root, new ReviewRequest("100", "default", null)))
            .Throws<IssueCommandException>();

        await Assert.That(error!.Code).IsEqualTo(1);
        await Assert.That(error.Message).Contains("In Progress");
    }

    [Test]
    public async Task Refuses_Second_Review()
    {
        using var repo = CreateRepo();
        IssueReviewer.Review(repo.Root, new ReviewRequest("100", "default", null));

        var error = await Assert.That(() => IssueReviewer.Review(repo.Root, new ReviewRequest("100", "default", null)))
            .Throws<IssueCommandException>();

        await Assert.That(error!.Message).Contains("Review");
    }

    [Test]
    public async Task Reports_Strict_Leftovers()
    {
        using var repo = CreateRepo();
        repo.Write(
            "Issues/In Progress/101. Infra - other.md",
            "# 101. Infra — other\n\n## Состояние работ\n\n[готово к ревью] 30.10.2026: сдано\n");
        repo.Commit("101 ready but not moved");

        var result = IssueReviewer.Review(repo.Root, new ReviewRequest("100", "default", null));

        await Assert.That(result.StrictFailures.Count).IsEqualTo(1);
        await Assert.That(result.StrictFailures[0]).IsEqualTo("101. Infra - other.md");
    }

    /// <summary>Свежий worktree: каталога `Review` нет — `review` создаёт его и переносит файл.</summary>
    [Test]
    public async Task Creates_Review_Queue_When_Missing()
    {
        using var repo = CreateRepo(reviewQueue: false);

        var result = IssueReviewer.Review(repo.Root, new ReviewRequest("100", "default", null));

        await Assert.That(result.To).IsEqualTo("Review/100. Feat - example.md");
        await Assert.That(Directory.Exists(Path.Combine(repo.Root, "Issues", "Review"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(repo.Root, "Issues", "Review", "100. Feat - example.md"))).IsTrue();
        await Assert.That(repo.GitOutput("status", "--porcelain").Trim()).IsEqualTo(string.Empty);
    }

    private static TempGitRepo CreateRepo(bool inProgress = true, bool reviewQueue = true)
    {
        var repo = new TempGitRepo("dev");
        repo.Write("Issues/COUNTER.md", "counter: 100\n\n100\n");
        Directory.CreateDirectory(Path.Combine(repo.Root, "Issues", "In Progress"));
        if (reviewQueue)
            Directory.CreateDirectory(Path.Combine(repo.Root, "Issues", "Review"));
        if (inProgress)
        {
            repo.Write(
                "Issues/In Progress/100. Feat - example.md",
                "# 100. Feat — example\n\n## Состояние работ\n\nслайс\n");
        }
        else
        {
            repo.Write("Issues/Backlog/100. Feat - example.md", "# 100. Feat — example\n");
        }

        repo.Commit("init");
        return repo;
    }
}
