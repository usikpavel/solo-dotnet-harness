using Issues.Core.Features.Locate;
using Issues.Features.Index;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

[NotInParallel]
public sealed class IndexLookupTests
{
    private const string Counter = "counter: 100\n\n100\n";

    [Test]
    public async Task Finds_Occurrences_In_All_Trees_Default_First()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        MoveToInProgress(repo, worktree);

        var index = IssueIndexBuilder.Build(repo.Root);
        var found = IndexLookup.Find(index, IssueId.Parse("100"));

        await Assert.That(found.Count).IsEqualTo(2);
        await Assert.That(found[0].TreeId).IsEqualTo("default");
        await Assert.That(found[0].Queue).IsEqualTo("Backlog");
        await Assert.That(found[1].Queue).IsEqualTo("In Progress");
        await Assert.That(found[1].FullPath).StartsWith(worktree);
    }

    [Test]
    public async Task Finds_Task_That_Exists_Only_In_Worktree()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/102-example", "wt-102");
        WriteIn(worktree, "Issues/Backlog/102. Feat - only in worktree.md", "# 102\n");
        repo.CommitIn(worktree, "102: new in worktree");

        var index = IssueIndexBuilder.Build(repo.Root);
        var found = IndexLookup.Find(index, IssueId.Parse("102"));

        await Assert.That(found.Count).IsEqualTo(1);
        await Assert.That(found[0].TreeId).IsNotEqualTo("default");
    }

    [Test]
    public async Task Tree_Filter_Selects_Copy_By_Id_And_By_Full_Path()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        MoveToInProgress(repo, worktree);
        var index = IssueIndexBuilder.Build(repo.Root);
        var worktreeId = Path.GetFileName(worktree);

        var byId = IndexLookup.Find(index, IssueId.Parse("100"), tree: worktreeId);
        var byPath = IndexLookup.Find(index, IssueId.Parse("100"), tree: worktree);

        await Assert.That(byId.Count).IsEqualTo(1);
        await Assert.That(byId[0].Queue).IsEqualTo("In Progress");
        await Assert.That(byPath.Single().FullPath).IsEqualTo(byId.Single().FullPath);
    }

    [Test]
    public async Task Queue_Filter_Normalizes_Name_And_Combines_With_Tree()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        MoveToInProgress(repo, worktree);
        var index = IssueIndexBuilder.Build(repo.Root);

        var inProgress = IndexLookup.Find(index, IssueId.Parse("100"), "in-progress");
        var none = IndexLookup.Find(index, IssueId.Parse("100"), "in-progress", "default");

        await Assert.That(inProgress.Count).IsEqualTo(1);
        await Assert.That(inProgress[0].TreeId).IsNotEqualTo("default");
        await Assert.That(none).IsEmpty();
    }

    [Test]
    public async Task Unknown_Tree_Throws_With_Hint()
    {
        using var repo = CreateRepo();
        var index = IssueIndexBuilder.Build(repo.Root);

        await Assert.That(() => IndexLookup.Find(index, IssueId.Parse("100"), tree: "nope"))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Unknown_Queue_Is_Reported()
    {
        using var repo = CreateRepo();
        var index = IssueIndexBuilder.Build(repo.Root);

        await Assert.That(() => IndexLookup.EnsureQueue(index, "Nope"))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Queues_Lists_Directories_Of_All_Trees()
    {
        using var repo = CreateRepo();
        var index = IssueIndexBuilder.Build(repo.Root);

        var queues = IndexLookup.Queues(index);

        await Assert.That(queues).Contains("Backlog");
        await Assert.That(queues).DoesNotContain("Nope");
    }

    [Test]
    public async Task Task_Lookup_Does_Not_Return_Subtasks()
    {
        using var repo = CreateRepo();
        var index = IssueIndexBuilder.Build(repo.Root);

        var task = IndexLookup.Find(index, IssueId.Parse("100"));
        var subtask = IndexLookup.Find(index, IssueId.Parse("100.1"));

        await Assert.That(task.All(item => item.RelativePath.Contains("100. Feat"))).IsTrue();
        await Assert.That(subtask.Single().RelativePath).IsEqualTo("Backlog/100/100.1. Sub.md");
    }

    private static TempGitRepo CreateRepo()
    {
        var repo = new TempGitRepo();
        repo.Write("Issues/COUNTER.md", Counter);
        repo.Write("Issues/Backlog/100. Feat - example.md", "# 100. Feat — example\n\nтекст\n");
        repo.Write("Issues/Backlog/100/100.1. Sub.md", "# 100.1. Sub\n");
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

    private static void WriteIn(string root, string relativePath, string content)
    {
        var path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }
}
