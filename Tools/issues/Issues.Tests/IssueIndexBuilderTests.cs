using Issues.Features.Index;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

[NotInParallel]
public sealed class IssueIndexBuilderTests
{
    private const string Counter = "counter: 100\n\n100\n";

    [Test]
    public async Task Collects_One_Issue_From_All_Trees()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        MoveToInProgress(repo, worktree);

        var index = IssueIndexBuilder.Build(repo.Root);
        var issue = index.Issues.Single(item => item.Id == "100");

        await Assert.That(index.Trees.Count).IsEqualTo(2);
        await Assert.That(index.Trees[0].IsDefault).IsTrue();
        await Assert.That(issue.Occurrences.Count).IsEqualTo(2);
        await Assert.That(issue.Occurrences.Any(item => item.TreeId == "default" && item.Queue == "Backlog")).IsTrue();
        await Assert.That(issue.Occurrences.Any(item => item.TreeId != "default" && item.Queue == "In Progress")).IsTrue();
        await Assert.That(issue.Title).IsEqualTo("100. Feat — example");
    }

    [Test]
    public async Task Marks_Uncommitted_Issue_File_As_Dirty()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        MoveToInProgress(repo, worktree);

        var path = Path.Combine(worktree, "Issues", "In Progress", "100. Feat - example.md");
        File.AppendAllText(path, "\nнезакоммиченная правка\n");

        var index = IssueIndexBuilder.Build(repo.Root);
        var issue = index.Issues.Single(item => item.Id == "100");

        await Assert.That(issue.Occurrences.Single(item => item.TreeId == "default").IsDirty).IsFalse();
        await Assert.That(issue.Occurrences.Single(item => item.TreeId != "default").IsDirty).IsTrue();
    }

    [Test]
    public async Task Groups_Subtasks_And_Materials_By_Number()
    {
        using var repo = CreateRepo();
        repo.Write("Issues/Backlog/100/100.1. Sub.md", "# 100.1. Sub\n");
        repo.Write("Issues/Backlog/100/Примеры к 100.md", "# Примеры\n");
        repo.Commit("subtask and material");

        var index = IssueIndexBuilder.Build(repo.Root);
        var parent = index.Issues.Single(item => item.Id == "100");
        var subtask = index.Issues.Single(item => item.Id == "100.1");

        await Assert.That(subtask.ParentId).IsEqualTo("100");
        await Assert.That(parent.ParentId).IsNull();
        await Assert.That(parent.Materials.Count).IsEqualTo(1);
        await Assert.That(parent.Materials[0].RelativePath).IsEqualTo("Backlog/100/Примеры к 100.md");
    }

    [Test]
    public async Task Warns_About_Same_Number_In_Two_Queues_Of_One_Tree()
    {
        using var repo = CreateRepo();
        repo.Write("Issues/In Progress/101. Feat - other.md", "# 101. Feat — other\n");
        repo.Commit("duplicate in one tree");

        var index = IssueIndexBuilder.Build(repo.Root);

        await Assert.That(index.Warnings.Any(item => item.Kind == "duplicate-in-tree" && item.Issue == "101")).IsTrue();
    }

    [Test]
    public async Task Warns_When_Max_Number_Is_Ahead_Of_Counter()
    {
        using var repo = CreateRepo();
        repo.Write("Issues/Backlog/105. Feat - ahead.md", "# 105. Feat — ahead\n");
        repo.Commit("ahead of counter");

        var index = IssueIndexBuilder.Build(repo.Root);

        await Assert.That(index.Counter).IsEqualTo(100);
        await Assert.That(index.MaxNumber).IsEqualTo(105);
        await Assert.That(index.Warnings.Any(item => item.Kind == "counter-behind")).IsTrue();
    }

    [Test]
    public async Task Shows_Issue_Only_Where_It_Exists_On_Disk()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        MoveToInProgress(repo, worktree);
        repo.Write("Issues/Backlog/102. Feat - new in default.md", "# 102. Feat — new in default\n");
        repo.Commit("new issue only in default tree");

        var index = IssueIndexBuilder.Build(repo.Root);
        var issue = index.Issues.Single(item => item.Id == "102");

        await Assert.That(issue.Occurrences.Count).IsEqualTo(1);
        await Assert.That(issue.Occurrences[0].TreeId).IsEqualTo("default");
        await Assert.That(index.Warnings.Any(item => item.Kind is "behind" or "stale")).IsFalse();
    }

    [Test]
    public async Task Indexes_Category_Of_Issue_And_Of_Each_Occurrence()
    {
        using var repo = CreateRepo();
        repo.Write("Issues/Backlog/102. Infra - tools.md", "# 102. Infra — tools\n");
        repo.Write("Issues/Backlog/100/100.1. Sub.md", "# 100.1. Sub\n");
        repo.Commit("infra task");

        var index = IssueIndexBuilder.Build(repo.Root);
        var task = index.Issues.Single(item => item.Id == "102");
        var subtask = index.Issues.Single(item => item.Id == "100.1");

        await Assert.That(task.Category).IsEqualTo("Infra");
        await Assert.That(task.Occurrences[0].Category).IsEqualTo("Infra");
        await Assert.That(subtask.Category).IsEqualTo("Other");
    }

    private static TempGitRepo CreateRepo()
    {
        var repo = new TempGitRepo();
        repo.Write("Issues/COUNTER.md", Counter);
        repo.Write("Issues/Backlog/100. Feat - example.md", "# 100. Feat — example\n\nтекст\n");
        repo.Write("Issues/Backlog/101. Feat - other.md", "# 101. Feat — other\n");
        repo.Commit("init");
        return repo;
    }

    private static void MoveToInProgress(TempGitRepo repo, string worktree)
    {
        Directory.CreateDirectory(Path.Combine(worktree, "Issues", "In Progress"));
        repo.GitIn(
            worktree,
            "mv",
            "Issues/Backlog/100. Feat - example.md",
            "Issues/In Progress/100. Feat - example.md");
        repo.CommitIn(worktree, "100: taken in progress");
    }
}
