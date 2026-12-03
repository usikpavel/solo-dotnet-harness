using Issues.Features.Counter;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

/// <summary>Счётчик номеров: резерв под блокировкой по всем деревьям, коммит в dev, отказы на чужих ветках.</summary>
[NotInParallel]
public sealed class CounterReserverTests
{
    private const string CounterContent = "counter: 100\n\n100\n";

    [Test]
    public async Task Reserve_Takes_Max_Across_Trees_And_Commits_To_Dev()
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

        var change = CounterReserver.Reserve(repo.Root);

        await Assert.That(change.Number).IsEqualTo(102);
        await Assert.That(change.Previous).IsEqualTo(100);
        await Assert.That(change.Tree).IsEqualTo("default");
        await Assert.That(change.Branch).IsEqualTo("dev");
        await Assert.That(ReadCounter(repo.Root)).IsEqualTo(102);
        await Assert.That(repo.GitOutput("status", "--porcelain").Trim()).IsEqualTo(string.Empty);
        await Assert.That(repo.GitOutput("log", "-1", "--pretty=%s")).Contains("102");
    }

    [Test]
    public async Task Parallel_Reserves_Give_Different_Numbers()
    {
        using var repo = CreateRepo();

        var numbers = await Task.WhenAll(
            Task.Run(() => CounterReserver.Reserve(repo.Root).Number),
            Task.Run(() => CounterReserver.Reserve(repo.Root).Number));

        await Assert.That(numbers.Distinct().Count()).IsEqualTo(2);
        await Assert.That(ReadCounter(repo.Root)).IsEqualTo(numbers.Max());
        var reserveCommits = repo
            .GitOutput("log", "--pretty=%s")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Count(line => line.Contains("зарезервирован", StringComparison.Ordinal));
        await Assert.That(reserveCommits).IsEqualTo(2);
    }

    [Test]
    public async Task Reserve_From_Worktree_Writes_To_Main_Tree_Only()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");

        var change = CounterReserver.Reserve(worktree);

        await Assert.That(change.Number).IsEqualTo(102);
        await Assert.That(ReadCounter(repo.Root)).IsEqualTo(102);
        await Assert.That(ReadCounter(worktree)).IsEqualTo(100);
    }

    [Test]
    public async Task Reserve_Refuses_When_Main_Tree_Is_Not_On_Dev()
    {
        using var repo = CreateRepo("main");

        await Assert.That(() => CounterReserver.Reserve(repo.Root)).Throws<InvalidOperationException>();
        await Assert.That(() => CounterReserver.Set(repo.Root, 150)).Throws<InvalidOperationException>();
        await Assert.That(ReadCounter(repo.Root)).IsEqualTo(100);
    }

    [Test]
    public async Task Reserve_Refuses_When_Counter_Is_Dirty()
    {
        using var repo = CreateRepo();
        File.AppendAllText(Path.Combine(repo.Root, "Issues", "COUNTER.md"), "\n");

        await Assert.That(() => CounterReserver.Reserve(repo.Root)).Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Set_Commits_And_Sync_Does_Not_Invent_Numbers()
    {
        using var repo = CreateRepo();

        var set = CounterReserver.Set(repo.Root, 150);
        var sync = CounterReserver.Sync(repo.Root);

        await Assert.That(set.Number).IsEqualTo(150);
        await Assert.That(set.Commit).IsNotNull();
        await Assert.That(ReadCounter(repo.Root)).IsEqualTo(150);
        await Assert.That(sync.Number).IsEqualTo(150);
        await Assert.That(sync.Commit).IsNull();
        await Assert.That(repo.GitOutput("status", "--porcelain").Trim()).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Sync_Raises_Counter_To_Max_Number()
    {
        using var repo = CreateRepo();
        repo.Write("Issues/Backlog/110. Feat - ahead.md", "# 110. Feat — ahead\n");
        repo.Commit("110 created");
        repo.AddWorktree("issue/100-example", "wt-100");

        var sync = CounterReserver.Sync(repo.Root);

        await Assert.That(sync.Number).IsEqualTo(110);
        await Assert.That(sync.Commit).IsNotNull();
        await Assert.That(ReadCounter(repo.Root)).IsEqualTo(110);
    }

    [Test]
    public async Task State_Reads_Main_Tree_Counter_From_Any_Tree()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        CounterReserver.Set(repo.Root, 150);

        var state = CounterReserver.State(worktree);

        await Assert.That(state.Counter).IsEqualTo(150);
        await Assert.That(state.Next).IsEqualTo(151);
    }

    private static TempGitRepo CreateRepo(string branch = "dev")
    {
        var repo = new TempGitRepo(branch);
        repo.Write("Issues/COUNTER.md", CounterContent);
        repo.Write("Issues/Backlog/100. Feat - example.md", "# 100. Feat — example\n\nтекст\n");
        repo.Write("Issues/Backlog/101. Feat - other.md", "# 101. Feat — other\n");
        repo.Commit("init");
        return repo;
    }

    private static int ReadCounter(string treeRoot)
        => new CounterFile(Path.Combine(treeRoot, "Issues", "COUNTER.md")).Read();
}
