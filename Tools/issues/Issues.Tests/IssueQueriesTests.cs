using System.Security.Cryptography;
using Issues.Features.Index;
using Issues.Features.Locate;
using Issues.Features.Mcp;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

[NotInParallel]
public sealed class IssueQueriesTests
{
    [Test]
    public async Task List_By_Number_Returns_Task_With_Subtasks()
    {
        using var repo = CreateRepo();

        var index = IssueIndexBuilder.Build(repo.Root);
        var issues = IssueQueries.List(index, new IssueListFilter(null, null, "100", null));

        await Assert.That(issues.Count).IsEqualTo(2);
        await Assert.That(issues.Any(issue => issue.Id == "100")).IsTrue();
        await Assert.That(issues.Any(issue => issue.Id == "100.1")).IsTrue();
    }

    [Test]
    public async Task List_Filters_By_Tree_Queue_And_Text()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        Directory.CreateDirectory(Path.Combine(worktree, "Issues", "In Progress"));
        repo.GitIn(
            worktree,
            "mv",
            "Issues/Backlog/100. Feat - example.md",
            "Issues/In Progress/100. Feat - example.md");
        repo.CommitIn(worktree, "100: taken");

        var index = IssueIndexBuilder.Build(repo.Root);

        var byTree = IssueQueries.List(index, new IssueListFilter("default", null, null, null));
        var byQueue = IssueQueries.List(index, new IssueListFilter(null, "In Progress", null, null));
        var byText = IssueQueries.List(index, new IssueListFilter(null, null, null, "sub"));

        await Assert.That(byTree.All(issue => issue.Occurrences.Any(item => item.TreeId == "default"))).IsTrue();
        await Assert.That(byQueue.Count).IsEqualTo(1);
        await Assert.That(byQueue[0].Id).IsEqualTo("100");
        await Assert.That(byText.Count).IsEqualTo(1);
        await Assert.That(byText[0].Id).IsEqualTo("100.1");
    }

    [Test]
    public async Task Show_Requires_Tree_When_Issue_Is_In_Several_Trees()
    {
        using var repo = CreateRepoWithWorktree();

        var index = IssueIndexBuilder.Build(repo.Root);
        var result = IssueQueries.Show(index, "100", null);

        await Assert.That(result.Content).IsNull();
        await Assert.That(result.Variants.Count).IsEqualTo(2);
        await Assert.That(result.Error).Contains("tree");
    }

    [Test]
    public async Task Show_Returns_Content_For_Chosen_Tree()
    {
        using var repo = CreateRepoWithWorktree();

        var index = IssueIndexBuilder.Build(repo.Root);
        var result = IssueQueries.Show(index, "100", "default");

        await Assert.That(result.Error).IsNull();
        await Assert.That(result.Content).IsNotNull();
        await Assert.That(result.Content!.TreeId).IsEqualTo("default");
        await Assert.That(result.Content.Queue).IsEqualTo("Backlog");
        await Assert.That(result.Content.Content).Contains("100. Feat");
    }

    [Test]
    public async Task Show_Reports_Unknown_Issue_And_Bad_Number()
    {
        using var repo = CreateRepo();
        var index = IssueIndexBuilder.Build(repo.Root);

        var unknown = IssueQueries.Show(index, "999", null);
        var bad = IssueQueries.Show(index, "не номер", null);

        await Assert.That(unknown.Error).Contains("не найдена");
        await Assert.That(bad.Error).IsNotNull();
        await Assert.That(bad.Content).IsNull();
    }

    [Test]
    public async Task List_Filters_By_Category()
    {
        using var repo = CreateRepo();
        repo.Write("Issues/Backlog/101. Infra - tools.md", "# 101. Infra — tools\n");
        repo.Commit("infra task");

        var index = IssueIndexBuilder.Build(repo.Root);
        var infra = IssueQueries.List(index, new IssueListFilter(null, null, null, null, "infra"));
        var feats = IssueQueries.List(index, new IssueListFilter(null, null, null, null, "Feat"));

        await Assert.That(infra.Count).IsEqualTo(1);
        await Assert.That(infra[0].Id).IsEqualTo("101");
        await Assert.That(infra[0].Category).IsEqualTo("Infra");
        await Assert.That(feats.Any(issue => issue.Id == "100")).IsTrue();
        await Assert.That(feats.Any(issue => issue.Id == "101")).IsFalse();
    }

    [Test]
    public async Task Find_And_Show_Accept_Category()
    {
        using var repo = CreateRepo();
#pragma warning disable TUnit0055 // перехват Console.Out — единственный способ проверить вывод CLI
        var output = new StringWriter();
        var original = Console.Out;
        Console.SetOut(output);
        try
        {
            var hit = IssueQueryCommands.Find(repo.Root, "100", null, null, json: true, category: "Feat");
            var miss = IssueQueryCommands.Find(repo.Root, "100", null, null, json: false, category: "Infra");
            var list = IssueQueryCommands.Find(repo.Root, "", null, null, json: true, category: "Feat");
            var unknown = IssueQueryCommands.Find(repo.Root, "", null, null, json: false, category: "Inbox");
            var show = IssueQueryCommands.Show(
                repo.Root, "100", null, null, pathOnly: true, json: false, category: "Feat");
            var showMiss = IssueQueryCommands.Show(
                repo.Root, "100", null, null, pathOnly: true, json: false, category: "Infra");

            await Assert.That(hit).IsEqualTo(0);
            await Assert.That(miss).IsEqualTo(2);
            await Assert.That(list).IsEqualTo(0);
            await Assert.That(unknown).IsEqualTo(1);
            await Assert.That(show).IsEqualTo(0);
            await Assert.That(showMiss).IsEqualTo(2);
            await Assert.That(output.ToString()).Contains("\"Category\"");
        }
        finally
        {
            Console.SetOut(original);
        }
#pragma warning restore TUnit0055
    }

    [Test]
    public async Task Show_Hash_Prints_Path_Queue_And_Sha256()
    {
        using var repo = CreateRepo();
        var expected = Convert.ToHexString(SHA256.HashData(
            File.ReadAllBytes(Path.Combine(repo.Root, "Issues", "Backlog", "100. Feat - example.md"))));
#pragma warning disable TUnit0055 // перехват Console.Out — единственный способ проверить вывод CLI
        var output = new StringWriter();
        var original = Console.Out;
        Console.SetOut(output);
        try
        {
            var code = IssueQueryCommands.Show(
                repo.Root, "100", null, null, pathOnly: false, json: false, hash: true);
            var conflict = IssueQueryCommands.Show(
                repo.Root, "100", null, null, pathOnly: true, json: false, hash: true);

            await Assert.That(code).IsEqualTo(0);
            await Assert.That(conflict).IsEqualTo(1);
            await Assert.That(output.ToString()).Contains("Issues/Backlog/100. Feat - example.md");
            await Assert.That(output.ToString()).Contains("queue: Backlog");
            await Assert.That(output.ToString()).Contains(expected);
        }
        finally
        {
            Console.SetOut(original);
        }
#pragma warning restore TUnit0055
    }

    private static TempGitRepo CreateRepo()
    {
        var repo = new TempGitRepo();
        repo.Write("Issues/COUNTER.md", "counter: 100\n\n100\n");
        repo.Write("Issues/Backlog/100. Feat - example.md", "# 100. Feat — example\n\nтекст\n");
        repo.Write("Issues/Backlog/100/100.1. Sub.md", "# 100.1. Sub\n");
        repo.Commit("init");
        return repo;
    }

    private static TempGitRepo CreateRepoWithWorktree()
    {
        var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        Directory.CreateDirectory(Path.Combine(worktree, "Issues", "In Progress"));
        repo.GitIn(
            worktree,
            "mv",
            "Issues/Backlog/100. Feat - example.md",
            "Issues/In Progress/100. Feat - example.md");
        repo.CommitIn(worktree, "100: taken");
        return repo;
    }
}
