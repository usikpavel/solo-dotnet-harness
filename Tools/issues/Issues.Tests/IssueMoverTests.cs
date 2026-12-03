using System.Security.Cryptography;
using Issues.Features.Move;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

/// <summary>Перемещение задачи: одно дерево, один файл, ожидаемый хеш, отказы на грязный файл и чужую очередь.</summary>
[NotInParallel]
public sealed class IssueMoverTests
{
    [Test]
    public async Task Moves_One_File_In_One_Tree_And_Commits()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        var treeId = Path.GetFileName(worktree);
        EnsureQueue(worktree, "In Progress");
        var hash = Hash(Path.Combine(worktree, "Issues", "Backlog", "100. Feat - example.md"));

        var result = IssueMover.Move(repo.Root, new MoveRequest("100", treeId, "In Progress", hash, Commit: true));

        await Assert.That(result.Number).IsEqualTo("100");
        await Assert.That(result.From).IsEqualTo("Backlog/100. Feat - example.md");
        await Assert.That(result.To).IsEqualTo("In Progress/100. Feat - example.md");
        await Assert.That(result.Commit).Contains("100: файл задачи → In Progress (#100)");
        await Assert.That(File.Exists(Path.Combine(worktree, "Issues", "In Progress", "100. Feat - example.md"))).IsTrue();
        await Assert.That(repo.GitOutputIn(worktree, "status", "--porcelain").Trim()).IsEqualTo(string.Empty);
        await Assert.That(repo.GitOutputIn(worktree, "log", "-1", "--pretty=%s")).Contains("In Progress");
    }

    [Test]
    public async Task Move_In_One_Tree_Does_Not_Touch_Another()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        var treeId = Path.GetFileName(worktree);
        EnsureQueue(worktree, "In Progress");
        var hash = Hash(Path.Combine(worktree, "Issues", "Backlog", "100. Feat - example.md"));

        IssueMover.Move(repo.Root, new MoveRequest("100", treeId, "In Progress", hash, Commit: true));

        await Assert.That(File.Exists(Path.Combine(repo.Root, "Issues", "Backlog", "100. Feat - example.md"))).IsTrue();
        await Assert.That(repo.GitOutput("status", "--porcelain").Trim()).IsEqualTo(string.Empty);
        await Assert.That(repo.GitOutput("log", "--pretty=%s")).DoesNotContain("файл задачи");
    }

    [Test]
    public async Task Refuses_When_Hash_Does_Not_Match()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        var treeId = Path.GetFileName(worktree);
        EnsureQueue(worktree, "In Progress");

        var error = await Assert.That(() => IssueMover.Move(
                repo.Root,
                new MoveRequest("100", treeId, "In Progress", "DEADBEEF", Commit: true)))
            .Throws<IssueMoveException>();

        await Assert.That(error!.Code).IsEqualTo(4);
        await Assert.That(error.Message).Contains("409");
        await Assert.That(File.Exists(Path.Combine(worktree, "Issues", "Backlog", "100. Feat - example.md"))).IsTrue();
    }

    [Test]
    public async Task Moves_Clean_File_Without_Expected_Hash()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        var treeId = Path.GetFileName(worktree);
        EnsureQueue(worktree, "In Progress");

        var result = IssueMover.Move(repo.Root, new MoveRequest("100", treeId, "In Progress", null, Commit: true));

        await Assert.That(result.To).IsEqualTo("In Progress/100. Feat - example.md");
        await Assert.That(repo.GitOutputIn(worktree, "status", "--porcelain").Trim()).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Refuses_Dirty_File_Without_Explicit_Hash()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        var treeId = Path.GetFileName(worktree);
        EnsureQueue(worktree, "In Progress");
        var path = Path.Combine(worktree, "Issues", "Backlog", "100. Feat - example.md");
        File.AppendAllText(path, "\nнезакоммиченная правка\n");

        var error = await Assert.That(() => IssueMover.Move(
                repo.Root,
                new MoveRequest("100", treeId, "In Progress", null, Commit: true)))
            .Throws<IssueMoveException>();

        await Assert.That(error!.Code).IsEqualTo(1);
        await Assert.That(error.Message).Contains("изменён");
        await Assert.That(error.Message).Contains("--force");
        await Assert.That(File.Exists(path)).IsTrue();
    }

    [Test]
    public async Task Moves_Dirty_File_With_Explicit_Hash()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        var treeId = Path.GetFileName(worktree);
        EnsureQueue(worktree, "In Progress");
        var path = Path.Combine(worktree, "Issues", "Backlog", "100. Feat - example.md");
        File.AppendAllText(path, "\nправка перед сдачей\n");

        IssueMover.Move(repo.Root, new MoveRequest("100", treeId, "In Progress", Hash(path), Commit: true));

        var moved = Path.Combine(worktree, "Issues", "In Progress", "100. Feat - example.md");
        await Assert.That(File.ReadAllText(moved)).Contains("правка перед сдачей");
        await Assert.That(repo.GitOutputIn(worktree, "status", "--porcelain").Trim()).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Force_Moves_Dirty_File_Without_Hash()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        var treeId = Path.GetFileName(worktree);
        EnsureQueue(worktree, "In Progress");
        var path = Path.Combine(worktree, "Issues", "Backlog", "100. Feat - example.md");
        File.AppendAllText(path, "\nправка перед сдачей\n");

        var result = IssueMover.Move(
            repo.Root,
            new MoveRequest("100", treeId, "In Progress", null, Commit: true, Force: true));

        await Assert.That(result.To).IsEqualTo("In Progress/100. Feat - example.md");
        await Assert.That(repo.GitOutputIn(worktree, "status", "--porcelain").Trim()).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Refuses_Unknown_Tree_And_Queue()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        var treeId = Path.GetFileName(worktree);
        EnsureQueue(worktree, "In Progress");
        var hash = Hash(Path.Combine(worktree, "Issues", "Backlog", "100. Feat - example.md"));

        var unknownTree = await Assert.That(() => IssueMover.Move(
                repo.Root,
                new MoveRequest("100", "no-such-tree", "In Progress", hash, Commit: true)))
            .Throws<IssueMoveException>();
        var unknownQueue = await Assert.That(() => IssueMover.Move(
                repo.Root,
                new MoveRequest("100", treeId, "No Such Queue", hash, Commit: true)))
            .Throws<IssueMoveException>();

        await Assert.That(unknownTree!.Message).Contains("no-such-tree");
        await Assert.That(unknownQueue!.Message).Contains("No Such Queue");
    }

    [Test]
    public async Task No_Commit_Leaves_Move_Staged()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        var treeId = Path.GetFileName(worktree);
        EnsureQueue(worktree, "In Progress");
        var hash = Hash(Path.Combine(worktree, "Issues", "Backlog", "100. Feat - example.md"));

        var result = IssueMover.Move(repo.Root, new MoveRequest("100", treeId, "In Progress", hash, Commit: false));

        await Assert.That(result.Commit).IsNull();
        await Assert.That(repo.GitOutputIn(worktree, "status", "--porcelain")).Contains("In Progress");
        await Assert.That(repo.GitOutputIn(worktree, "log", "--pretty=%s")).DoesNotContain("файл задачи");
    }

    [Test]
    public async Task Moves_Subtask_In_Main_Tree_Keeping_Folder()
    {
        using var repo = CreateRepo();
        EnsureQueue(repo.Root, "Review");
        repo.Write("Issues/In Progress/100/100.1. Sub.md", "# 100.1. Sub\n");
        repo.Commit("subtask");
        var hash = Hash(Path.Combine(repo.Root, "Issues", "In Progress", "100", "100.1. Sub.md"));

        var result = IssueMover.Move(repo.Root, new MoveRequest("100.1", "default", "Review", hash, Commit: true));

        await Assert.That(result.From).IsEqualTo("In Progress/100/100.1. Sub.md");
        await Assert.That(result.To).IsEqualTo("Review/100/100.1. Sub.md");
        await Assert.That(File.Exists(Path.Combine(repo.Root, "Issues", "Review", "100", "100.1. Sub.md"))).IsTrue();
        await Assert.That(result.Commit).Contains("(#100)");
    }

    /// <summary>Переименование до переезда: в индексе пара `R было -> стало`, коммит один — переезд.</summary>
    [Test]
    public async Task Moves_Renamed_File_In_One_Commit()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        var treeId = Path.GetFileName(worktree);
        EnsureQueue(worktree, "In Progress");
        var original = "Issues/Backlog/100. Feat - example.md";
        var renamed = "Issues/Backlog/100. Test - example.md";
        repo.GitIn(worktree, "mv", original, renamed);
        var path = Path.Combine(worktree, "Issues", "Backlog", "100. Test - example.md");

        var result = IssueMover.Move(repo.Root, new MoveRequest("100", treeId, "In Progress", Hash(path), Commit: true));

        await Assert.That(result.To).IsEqualTo("In Progress/100. Test - example.md");
        await Assert.That(repo.GitOutputIn(worktree, "status", "--porcelain").Trim()).IsEqualTo(string.Empty);
        var committed = repo.GitOutputIn(worktree, "ls-tree", "-r", "--name-only", "HEAD");
        await Assert.That(committed).DoesNotContain("100. Feat - example.md");
        await Assert.That(committed).Contains("Issues/In Progress/100. Test - example.md");
    }

    /// <summary>Коммит упал — переезд откатывается: файл остаётся на прежнем месте.</summary>
    [Test]
    public async Task Rolls_Back_Move_When_Commit_Fails()
    {
        using var repo = CreateRepo();
        var worktree = repo.AddWorktree("issue/100-example", "wt-100");
        var treeId = Path.GetFileName(worktree);
        EnsureQueue(worktree, "In Progress");
        var hooks = Path.Combine(worktree, "test-hooks");
        Directory.CreateDirectory(hooks);
        File.WriteAllText(Path.Combine(hooks, "pre-commit"), "#!/bin/sh\nexit 1\n");
        repo.GitIn(worktree, "config", "core.hooksPath", hooks);
        var backlog = Path.Combine(worktree, "Issues", "Backlog", "100. Feat - example.md");
        var hash = Hash(backlog);

        await Assert.That(() => IssueMover.Move(
                repo.Root,
                new MoveRequest("100", treeId, "In Progress", hash, Commit: true)))
            .Throws<InvalidOperationException>();

        await Assert.That(File.Exists(backlog)).IsTrue();
        await Assert.That(File.Exists(Path.Combine(worktree, "Issues", "In Progress", "100. Feat - example.md"))).IsFalse();
        await Assert.That(repo.GitOutputIn(worktree, "status", "--porcelain", "--", "Issues").Trim()).IsEqualTo(string.Empty);
    }

    /// <summary>Пустой каталог очереди git не хранит: `move` создаёт его при первом переезде.</summary>
    [Test]
    public async Task Creates_Target_Queue_When_Missing()
    {
        using var repo = CreateRepo();
        repo.Write("Issues/In Progress/101. Feat - example.md", "# 101. Feat — example\n");
        repo.Commit("in progress");
        var hash = Hash(Path.Combine(repo.Root, "Issues", "In Progress", "101. Feat - example.md"));

        var result = IssueMover.Move(repo.Root, new MoveRequest("101", "default", "Review", hash, Commit: true));

        await Assert.That(result.To).IsEqualTo("Review/101. Feat - example.md");
        await Assert.That(Directory.Exists(Path.Combine(repo.Root, "Issues", "Review"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(repo.Root, "Issues", "Review", "101. Feat - example.md"))).IsTrue();
        await Assert.That(repo.GitOutput("status", "--porcelain").Trim()).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Rewrites_Relative_Links_On_Move()
    {
        using var repo = CreateRepo();
        EnsureQueue(repo.Root, "In Progress");
        EnsureQueue(repo.Root, "Review");
        repo.Write("Issues/In Progress/012. Infra - parent.md", "# 012. Parent\n");
        repo.Write(
            "Issues/In Progress/12/12.7. Sub.md",
            "# 12.7. Sub\n\n- " + Link("012. Parent", "../012. Infra - parent.md") + "\n- "
            + Link("Пример", "Пример.md") + "\n");
        repo.Write("Issues/In Progress/12/Пример.md", "# Пример\n");
        repo.Commit("subtask");
        var path = Path.Combine(repo.Root, "Issues", "In Progress", "12", "12.7. Sub.md");

        IssueMover.Move(repo.Root, new MoveRequest("12.7", "default", "Review", Hash(path), Commit: true));

        var text = File.ReadAllText(Path.Combine(repo.Root, "Issues", "Review", "12", "12.7. Sub.md"));
        await Assert.That(text).Contains(Link("012. Parent", "../../In Progress/012. Infra - parent.md"));
        await Assert.That(text).Contains(Link("Пример", "../../In Progress/12/Пример.md"));
        await Assert.That(repo.GitOutput("status", "--porcelain").Trim()).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Keeps_Broken_Links_As_Is_On_Move()
    {
        using var repo = CreateRepo();
        EnsureQueue(repo.Root, "In Progress");
        EnsureQueue(repo.Root, "Review");
        repo.Write(
            "Issues/In Progress/12/12.7. Sub.md",
            "# 12.7. Sub\n\n- " + Link("Нет", "../Нет.md") + "\n");
        repo.Commit("subtask");
        var path = Path.Combine(repo.Root, "Issues", "In Progress", "12", "12.7. Sub.md");

        IssueMover.Move(repo.Root, new MoveRequest("12.7", "default", "Review", Hash(path), Commit: true));

        var text = File.ReadAllText(Path.Combine(repo.Root, "Issues", "Review", "12", "12.7. Sub.md"));
        await Assert.That(text).Contains(Link("Нет", "../Нет.md"));
    }

    /// <summary>Ссылка из другой задачи на перемещённый файл пересобирается: старый путь перестаёт существовать.</summary>
    [Test]
    public async Task Rewrites_Inbound_Links_On_Move()
    {
        using var repo = CreateRepo();
        EnsureQueue(repo.Root, "Review");
        repo.Write(
            "Issues/In Progress/012. Parent.md",
            "# 012. Parent\n\n- " + Link("Подзадача", "12/12.7. Sub.md") + "\n");
        repo.Write("Issues/In Progress/12/12.7. Sub.md", "# 12.7. Sub\n");
        repo.Commit("parent links to subtask");
        var path = Path.Combine(repo.Root, "Issues", "In Progress", "12", "12.7. Sub.md");

        IssueMover.Move(repo.Root, new MoveRequest("12.7", "default", "Review", Hash(path), Commit: true));

        var parent = File.ReadAllText(Path.Combine(repo.Root, "Issues", "In Progress", "012. Parent.md"));
        await Assert.That(parent).Contains(Link("Подзадача", "../Review/12/12.7. Sub.md"));
        await Assert.That(repo.GitOutput("status", "--porcelain").Trim()).IsEqualTo(string.Empty);
    }

    static string Link(string text, string target) =>
        ((char)91).ToString() + text + (char)93 + "(" + "<" + target + ">" + ")";

    private static TempGitRepo CreateRepo()
    {
        var repo = new TempGitRepo("dev");
        repo.Write("Issues/COUNTER.md", "counter: 100\n\n100\n");
        repo.Write("Issues/Backlog/100. Feat - example.md", "# 100. Feat — example\n\nтекст\n");
        repo.Commit("init");
        return repo;
    }

    private static void EnsureQueue(string treeRoot, string queue)
        => Directory.CreateDirectory(Path.Combine(treeRoot, "Issues", queue));

    private static string Hash(string path)
        => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
}
