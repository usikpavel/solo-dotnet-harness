using Issues.Features.Locate;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

[NotInParallel]
public sealed class IssueQueryCommandsTests
{
    private const string Counter = "counter: 100\n\n100\n";
    private const string DefaultPath = "Backlog/100. Feat - example.md";

    [Test]
    public async Task Find_Prints_Relative_Path_For_Single_Occurrence()
    {
        using var repo = CreateRepo();

        var result = Run(() => IssueQueryCommands.Find(repo.Root, "100", null, null, json: false));

        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(result.Output.Trim()).IsEqualTo("Issues/" + DefaultPath);
        await Assert.That(result.Error).IsEmpty();
    }

    [Test]
    public async Task Find_Lists_Tree_Queue_And_Path_For_Multiple_Occurrences()
    {
        using var repo = CreateRepo();
        var worktree = AddWorktreeCopy(repo);

        var result = Run(() => IssueQueryCommands.Find(repo.Root, "100", null, null, json: false));

        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(result.Output).Contains("default · Backlog · Issues/" + DefaultPath);
        await Assert.That(result.Output).Contains(Path.GetFileName(worktree) + " · In Progress · Issues/");
        await Assert.That(result.Error).Contains("--tree");
    }

    [Test]
    public async Task Find_Json_Carries_Tree_And_Hash()
    {
        using var repo = CreateRepo();
        AddWorktreeCopy(repo);

        var result = Run(() => IssueQueryCommands.Find(repo.Root, "100", null, null, json: true));

        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(result.Output).Contains("\"TreeId\"");
        await Assert.That(result.Output).Contains("\"Hash\"");
        await Assert.That(result.Output).Contains("\"Path\"");
        await Assert.That(result.Output).Contains("\"IsDirty\"");
    }

    [Test]
    public async Task Show_PathOnly_Returns_Absolute_Path_Of_Selected_Tree()
    {
        using var repo = CreateRepo();
        var worktree = AddWorktreeCopy(repo);

        var result = Run(() => IssueQueryCommands.Show(
            repo.Root,
            "100",
            null,
            Path.GetFileName(worktree),
            pathOnly: true,
            json: false));

        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(Path.IsPathRooted(result.Output.Trim())).IsTrue();
        await Assert.That(result.Output.Trim()).StartsWith(worktree);
    }

    [Test]
    public async Task Show_Lists_Places_When_Number_Is_In_Several_Trees()
    {
        using var repo = CreateRepo();
        AddWorktreeCopy(repo);

        var result = Run(() => IssueQueryCommands.Show(repo.Root, "100", null, null, false, false));

        await Assert.That(result.Code).IsEqualTo(3);
        await Assert.That(result.Output).Contains("default · Backlog");
        await Assert.That(result.Output).Contains("· In Progress");
        await Assert.That(result.Error).Contains("--tree");
    }

    [Test]
    public async Task Show_With_Queue_Returns_The_Single_Copy_Of_That_Queue()
    {
        using var repo = CreateRepo();
        AddWorktreeCopy(repo);

        var result = Run(() => IssueQueryCommands.Show(repo.Root, "100", "In Progress", null, false, false));

        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(result.Output).Contains("100. Feat — example");
        await Assert.That(result.Error).IsEmpty();
    }

    [Test]
    public async Task Show_With_Queue_Lists_Places_When_Queue_Has_Several_Copies()
    {
        using var repo = CreateRepo();
        var other = repo.AddWorktree("issue/100-other", "wt-100b");

        var result = Run(() => IssueQueryCommands.Show(repo.Root, "100", "Backlog", null, false, false));

        await Assert.That(result.Code).IsEqualTo(3);
        await Assert.That(result.Output).Contains("default · Backlog");
        await Assert.That(result.Output).Contains(Path.GetFileName(other) + " · Backlog");
        await Assert.That(result.Error).Contains("--queue");
    }

    [Test]
    public async Task Show_With_Queue_Reports_Missing_Copy_In_Existing_Queue()
    {
        using var repo = CreateRepo();
        Directory.CreateDirectory(Path.Combine(repo.Root, "Issues", "Review"));

        var result = Run(() => IssueQueryCommands.Show(repo.Root, "100", "Review", null, false, false));

        await Assert.That(result.Code).IsEqualTo(2);
        await Assert.That(result.Error).Contains("в очереди «Review»");
    }

    [Test]
    public async Task Show_With_Tree_Reads_Selected_Copy()
    {
        using var repo = CreateRepo();
        var worktree = AddWorktreeCopy(repo);

        var result = Run(() => IssueQueryCommands.Show(
            repo.Root,
            "100",
            "In Progress",
            Path.GetFileName(worktree),
            false,
            false));

        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(result.Output).Contains("100. Feat — example");
    }

    [Test]
    public async Task Show_Hash_Prints_Tree_And_Queue()
    {
        using var repo = CreateRepo();

        var result = Run(() => IssueQueryCommands.Show(
            repo.Root,
            "100",
            null,
            null,
            false,
            false,
            hash: true));

        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(result.Output).Contains("tree: default");
        await Assert.That(result.Output).Contains("queue: Backlog");
        await Assert.That(result.Output).Contains("sha256: ");
    }

    [Test]
    public async Task Find_Unknown_Tree_Returns_Input_Error()
    {
        using var repo = CreateRepo();

        var result = Run(() => IssueQueryCommands.Find(repo.Root, "100", null, "nope", false));

        await Assert.That(result.Code).IsEqualTo(1);
        await Assert.That(result.Error).Contains("дерево не найдено");
    }

    [Test]
    public async Task Find_Reports_Searched_Trees_When_Number_Is_Missing()
    {
        using var repo = CreateRepo();

        var result = Run(() => IssueQueryCommands.Find(repo.Root, "999", null, null, false));

        await Assert.That(result.Code).IsEqualTo(2);
        await Assert.That(result.Error).Contains("деревья: default");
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

    private static string AddWorktreeCopy(TempGitRepo repo)
    {
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        Directory.CreateDirectory(Path.Combine(worktree, "Issues", "In Progress"));
        repo.GitIn(
            worktree,
            "mv",
            "Issues/Backlog/100. Feat - example.md",
            "Issues/In Progress/100. Feat - example.md");
        repo.CommitIn(worktree, "100: taken in progress");
        return worktree;
    }

    private static (int Code, string Output, string Error) Run(Func<int> action)
    {
#pragma warning disable TUnit0055 // перехват Console — единственный способ проверить вывод CLI
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var originalOut = Console.Out;
        var originalError = Console.Error;
        try
        {
            Console.SetOut(stdout);
            Console.SetError(stderr);
            var code = action();
            return (code, stdout.ToString(), stderr.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }
#pragma warning restore TUnit0055
    }
}
