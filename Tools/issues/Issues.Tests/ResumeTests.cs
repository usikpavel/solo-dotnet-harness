using System.Globalization;
using System.Text.Json;
using Issues.Core.Features.Locate;
using Issues.Features.Index;
using Issues.Features.Resume;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

[NotInParallel]
public sealed class ResumeTests
{
    private const string Counter = "counter: 100\n\n100\n";

    [Test]
    public async Task Passport_Takes_Tree_Of_In_Progress_Occurrence()
    {
        using var repo = CreateRepo();
        var worktree = AddWorktreeCopy(repo);

        var passport = Passport(repo);

        await Assert.That(passport.Tree).IsEqualTo(Path.GetFileName(worktree));
        await Assert.That(passport.Branch).IsEqualTo("issue/100-example");
        await Assert.That(passport.Occurrences.Count).IsEqualTo(2);
        await Assert.That(passport.Occurrences[0].Queue).IsEqualTo("In Progress");
        await Assert.That(passport.Path).IsEqualTo("Issues/In Progress/100. Feat - example.md");
    }

    [Test]
    public async Task Subtask_And_Materials_Are_Listed()
    {
        using var repo = CreateRepo();
        repo.Write("Issues/Backlog/100/Примеры к 100.md", "# Примеры\n");
        repo.Commit("material");

        var passport = Passport(repo);

        await Assert.That(passport.Subtasks.Single().Id).IsEqualTo("100.1");
        await Assert.That(passport.Materials.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Subtask_Queue_Is_Taken_From_Task_Tree()
    {
        using var repo = CreateRepo();
        var worktree = AddWorktreeCopy(repo);
        Directory.CreateDirectory(Path.Combine(worktree, "Issues", "Review", "100"));
        repo.GitIn(
            worktree,
            "mv",
            "Issues/Backlog/100/100.1. Sub.md",
            "Issues/Review/100/100.1. Sub.md");
        repo.CommitIn(worktree, "подзадача в Review");

        var passport = Passport(repo);

        await Assert.That(passport.Subtasks.Single().Queue).IsEqualTo("Review");
    }

    [Test]
    public async Task Commits_Are_Limited_By_Default_And_Complete_With_Full()
    {
        using var repo = CreateRepo();
        var worktree = AddWorktreeCopy(repo);
        AddCommit(repo, worktree, "работа 1 (#100)");
        AddCommit(repo, worktree, "посторонний коммит");
        for (var index = 2; index <= 7; index++)
        {
            AddCommit(repo, worktree, $"работа {index} (#100)");
        }

        var passport = Passport(repo);
        var full = Passport(repo, full: true);

        await Assert.That(passport.Commits.Count).IsEqualTo(5);
        await Assert.That(full.Commits.Count).IsEqualTo(7);
        await Assert.That(full.Commits.All(commit => commit.Subject.Contains("(#100)"))).IsTrue();
    }

    [Test]
    public async Task Ahead_And_Behind_Match_Git()
    {
        using var repo = CreateRepo();
        var worktree = AddWorktreeCopy(repo);
        AddCommit(repo, worktree, "работа (#100)");
        repo.Write("Issues/Backlog/101. Feat - dev only.md", "# 101\n");
        repo.Commit("dev only");

        var counts = repo
            .GitOutput("rev-list", "--left-right", "--count", "dev...issue/100-example")
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var passport = Passport(repo);

        await Assert.That(passport.Behind).IsEqualTo(int.Parse(counts[0], CultureInfo.InvariantCulture));
        await Assert.That(passport.Ahead).IsEqualTo(int.Parse(counts[1], CultureInfo.InvariantCulture));
    }

    [Test]
    public async Task Dirty_Issue_File_Is_Reported_And_Listed_With_Full()
    {
        using var repo = CreateRepo();
        var worktree = AddWorktreeCopy(repo);
        File.AppendAllText(
            Path.Combine(worktree, "Issues", "In Progress", "100. Feat - example.md"),
            "\nправка\n");

        var passport = Passport(repo);
        var full = Passport(repo, full: true);

        await Assert.That(passport.HasDirtyIssueFiles).IsTrue();
        await Assert.That(full.DirtyIssueFiles).IsNotNull();
        await Assert.That(full.DirtyIssueFiles!.Any(file => file.EndsWith("100. Feat - example.md"))).IsTrue();
    }

    [Test]
    public async Task Full_Adds_DiffStat()
    {
        using var repo = CreateRepo();
        var worktree = AddWorktreeCopy(repo);
        File.WriteAllText(Path.Combine(worktree, "file.txt"), "текст\n");
        repo.CommitIn(worktree, "файл (#100)");

        var passport = Passport(repo);
        var full = Passport(repo, full: true);

        await Assert.That(passport.DiffStat).IsNull();
        await Assert.That(full.DiffStat).IsNotNull();
        await Assert.That(full.DiffStat!.Any(line => line.Contains("file.txt"))).IsTrue();
    }

    [Test]
    public async Task Unknown_Issue_Is_Not_Found()
    {
        using var repo = CreateRepo();

        var code = Run(repo.Root, "999", json: false, full: false, out _, out var error);

        await Assert.That(code).IsEqualTo(2);
        await Assert.That(error).Contains("999");
    }

    [Test]
    public async Task Text_Passport_Is_Compact_And_Has_File_Line()
    {
        using var repo = CreateRepo();
        AddWorktreeCopy(repo);

        var code = Run(repo.Root, "100", json: false, full: false, out var output, out _);
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(lines.Length).IsLessThanOrEqualTo(20);
        await Assert.That(lines[^1].Trim()).StartsWith("файл: Issues/In Progress/");
    }

    [Test]
    public async Task Json_Has_Passport_Fields()
    {
        using var repo = CreateRepo();
        AddWorktreeCopy(repo);

        var code = Run(repo.Root, "100", json: true, full: false, out var output, out _);
        using var document = JsonDocument.Parse(output);
        var root = document.RootElement;

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(root.GetProperty("Id").GetString()).IsEqualTo("100");
        await Assert.That(root.GetProperty("Branch").GetString()).IsEqualTo("issue/100-example");
        await Assert.That(root.GetProperty("Occurrences").GetArrayLength()).IsEqualTo(2);
        await Assert.That(root.GetProperty("Counter").GetInt32()).IsEqualTo(100);
        await Assert.That(root.GetProperty("Path").GetString()).IsEqualTo("Issues/In Progress/100. Feat - example.md");
        await Assert.That(root.TryGetProperty("DiffStat", out _)).IsFalse();
    }

    [Test]
    public async Task Text_Passport_Is_Written_As_One_Chunk()
    {
        using var repo = CreateRepo();
        AddWorktreeCopy(repo);

#pragma warning disable TUnit0055 // перехват Console — единственный способ проверить форму вывода CLI
        var stdout = new WriteCountingWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(stdout);
            var code = ResumeCommands.Print(repo.Root, "100", json: false, full: false);

            await Assert.That(code).IsEqualTo(0);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
#pragma warning restore TUnit0055

        await Assert.That(stdout.WriteCalls).IsEqualTo(1);
        await Assert.That(stdout.ToString()).Contains("дерево:");
        await Assert.That(stdout.ToString()).Contains("файл: Issues/In Progress/");
    }

    private static TaskPassport Passport(TempGitRepo repo, bool full = false)
    {
        var index = IssueIndexBuilder.Build(repo.Root);
        return TaskPassportBuilder.Build(index, IssueId.Parse("100"), full)!;
    }

    private static int Run(string repoRoot, string number, bool json, bool full, out string output, out string error)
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
            var code = ResumeCommands.Print(repoRoot, number, json, full);
            output = stdout.ToString();
            error = stderr.ToString();
            return code;
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }
#pragma warning restore TUnit0055
    }

    private sealed class WriteCountingWriter : StringWriter
    {
        public int WriteCalls { get; private set; }

        public override void Write(string? value)
        {
            WriteCalls++;
            base.Write(value);
        }
    }

    private static TempGitRepo CreateRepo()
    {
        var repo = new TempGitRepo("dev");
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
        repo.CommitIn(worktree, "файл задачи → In Progress");
        return worktree;
    }

    private static void AddCommit(TempGitRepo repo, string worktree, string message)
    {
        File.AppendAllText(Path.Combine(worktree, "file.txt"), message + "\n");
        repo.CommitIn(worktree, message);
    }
}
