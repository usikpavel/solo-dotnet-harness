using Issues.Core.Features.Locate;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

[NotInParallel]
public sealed class IssueLocatorTests
{
    [Test]
    public async Task Finds_Task_By_Number_Ignoring_Leading_Zeros()
    {
        using var repo = new TempRepo();
        repo.Write("Issues/Backlog/036. Refactor - task.md", "# 036");

        var found = IssueLocator.Find(repo.Root, IssueId.Parse("36"));

        await Assert.That(found.Count).IsEqualTo(1);
        await Assert.That(found[0].RelativePath).IsEqualTo("Issues/Backlog/036. Refactor - task.md");
        await Assert.That(found[0].Queue).IsEqualTo("Backlog");
        await Assert.That(found[0].Id).IsEqualTo("36");
    }

    [Test]
    public async Task Finds_Nested_Subtask()
    {
        using var repo = new TempRepo();
        repo.Write("Issues/In Progress/112/112.3/112.3.1. Sub.md", "# sub");

        var found = IssueLocator.Find(repo.Root, IssueId.Parse("112.3.1"));

        await Assert.That(found.Count).IsEqualTo(1);
        await Assert.That(found[0].RelativePath)
            .IsEqualTo("Issues/In Progress/112/112.3/112.3.1. Sub.md");
    }

    [Test]
    public async Task Task_Lookup_Does_Not_Return_Subtasks()
    {
        using var repo = new TempRepo();
        repo.Write("Issues/In Progress/112/112.1. Sub.md", "# sub");

        var found = IssueLocator.Find(repo.Root, IssueId.Parse("112"));

        await Assert.That(found).IsEmpty();
    }

    [Test]
    public async Task Returns_Empty_For_Unknown_Number()
    {
        using var repo = new TempRepo();
        repo.Write("Issues/Backlog/036. Task.md", "");

        var found = IssueLocator.Find(repo.Root, IssueId.Parse("99"));

        await Assert.That(found).IsEmpty();
    }

    [Test]
    public async Task Finds_Copies_In_Multiple_Queues()
    {
        using var repo = new TempRepo();
        repo.Write("Issues/Review/036. Task.md", "");
        repo.Write("Issues/Done/036. Task.md", "");

        var found = IssueLocator.Find(repo.Root, IssueId.Parse("036"));

        await Assert.That(found.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Queue_Filter_Limits_Search()
    {
        using var repo = new TempRepo();
        repo.Write("Issues/In Progress/036. Task.md", "");
        repo.Write("Issues/Done/036. Task.md", "");

        var found = IssueLocator.Find(repo.Root, IssueId.Parse("36"), "in-progress");

        await Assert.That(found.Count).IsEqualTo(1);
        await Assert.That(found[0].Queue).IsEqualTo("In Progress");
    }

    [Test]
    public async Task Unknown_Queue_Throws()
    {
        using var repo = new TempRepo();
        repo.Write("Issues/Backlog/036. Task.md", "");

        await Assert.That(() => IssueLocator.Find(repo.Root, IssueId.Parse("36"), "Nope"))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Read_Returns_Utf8_Cyrillic_Content()
    {
        using var repo = new TempRepo();
        repo.Write("Issues/Backlog/036. Task.md", "# Задача\n\nКириллица: ёжик.\n");

        var found = IssueLocator.Find(repo.Root, IssueId.Parse("36"));
        var content = IssueLocator.Read(found[0]);

        await Assert.That(content).Contains("Кириллица: ёжик.");
    }

    [Test]
    public async Task Parses_Number_Variants()
    {
        await Assert.That(IssueId.Parse("036").Normalized).IsEqualTo("36");
        await Assert.That(IssueId.Parse("#36").Normalized).IsEqualTo("36");
        await Assert.That(IssueId.Parse("112.03.1").Normalized).IsEqualTo("112.3.1");
    }

    [Test]
    public async Task Rejects_Invalid_Number()
    {
        await Assert.That(() => IssueId.Parse("abc")).Throws<ArgumentException>();
        await Assert.That(() => IssueId.Parse("36.")).Throws<ArgumentException>();
    }
}
