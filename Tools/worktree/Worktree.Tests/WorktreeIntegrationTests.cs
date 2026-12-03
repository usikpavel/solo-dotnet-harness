using System.Text.Json;
using TUnit.Assertions;
using TUnit.Core;
using Worktree.Common;
using Worktree.Features.Status;

namespace Worktree.Tests;

[NotInParallel]
public sealed class WorktreeIntegrationTests
{
    [Test]
    public async Task New_Worktree_Is_Can_Close_Then_In_Work_Then_Merged_Dirty()
    {
        using var repo = new TempGitRepo();
        repo.Write("AGENTS.md", "# test\n");
        repo.Commit("init");

        var worktreePath = repo.CreateWorktree("issue/188-test");
        var scanner = new WorktreeScanner(new GitClient(repo.Root), "main");

        var entry = await ReadOnlyWorktreeAsync(scanner, repo);
        await Assert.That(entry.Branch).IsEqualTo("issue/188-test");
        await Assert.That(entry.IssueNumber).IsEqualTo(188);
        await Assert.That(entry.State).IsEqualTo(WorktreeState.CanClose);
        await Assert.That(entry.Ahead).IsEqualTo(0);

        File.WriteAllText(Path.Combine(worktreePath, "work.txt"), "wip");
        repo.Git("-C", worktreePath, "add", "-A");
        repo.Git("-C", worktreePath, "commit", "-m", "work");

        entry = await ReadOnlyWorktreeAsync(scanner, repo);
        await Assert.That(entry.State).IsEqualTo(WorktreeState.InWork);
        await Assert.That(entry.Ahead).IsEqualTo(1);

        File.WriteAllText(Path.Combine(worktreePath, "dirty.txt"), "dirty");

        entry = await ReadOnlyWorktreeAsync(scanner, repo);
        await Assert.That(entry.State).IsEqualTo(WorktreeState.InWork);
        await Assert.That(entry.Changes).IsEqualTo(1);
    }

    [Test]
    public async Task Merged_Worktree_With_Ignored_Artifacts_Stays_Can_Close()
    {
        using var repo = new TempGitRepo();
        repo.Write("AGENTS.md", "# test\n");
        repo.Write(".gitignore", "bin/\n");
        repo.Commit("init");

        var worktreePath = repo.CreateWorktree("issue/189-test", "189-test");
        Directory.CreateDirectory(Path.Combine(worktreePath, "bin"));
        File.WriteAllText(Path.Combine(worktreePath, "bin", "artifact.dll"), "binary");

        var scanner = new WorktreeScanner(new GitClient(repo.Root), "main");
        var entry = await ReadOnlyWorktreeAsync(scanner, repo);

        await Assert.That(entry.State).IsEqualTo(WorktreeState.CanClose);
        await Assert.That(entry.Changes).IsEqualTo(0);
    }

    [Test]
    public async Task Detects_Behind_Base()
    {
        using var repo = new TempGitRepo();
        repo.Write("AGENTS.md", "# test\n");
        repo.Commit("init");
        repo.CreateWorktree("issue/190-test", "190-test");

        repo.Write("new.txt", "base moved");
        repo.Commit("base move");

        var scanner = new WorktreeScanner(new GitClient(repo.Root), "main");
        var entry = await ReadOnlyWorktreeAsync(scanner, repo);

        await Assert.That(entry.Behind).IsEqualTo(1);
        await Assert.That(entry.Ahead).IsEqualTo(0);
        await Assert.That(entry.State).IsEqualTo(WorktreeState.CanClose);
    }

    [Test]
    public async Task Worktree_Is_Not_Foreign_When_Local_Settings_Live_In_Default_Tree()
    {
        using var repo = new TempGitRepo();
        repo.Write("AGENTS.md", "# test\n");
        repo.Commit("init");

        var customRoot = Path.Combine(repo.Root, "custom worktrees");
        var worktreePath = Path.Combine(customRoot, "35-test");
        Directory.CreateDirectory(customRoot);
        repo.Git("worktree", "add", "-b", "issue/35-test", worktreePath, "main");

        var relative = Path.Combine("Tools", "worktree", "Worktree", "bin", "Release", "net10.0");
        var worktreeExe = Path.Combine(worktreePath, relative);
        var defaultExe = Path.Combine(repo.Root, relative);
        Directory.CreateDirectory(defaultExe);
        File.WriteAllText(
            Path.Combine(defaultExe, "appsettings.Local.json"),
            JsonSerializer.Serialize(new { WorktreesRoot = customRoot }));

        var settings = WorktreeSettings.LoadForTree(worktreeExe, worktreePath, repo.Root);
        var scanner = new WorktreeScanner(new GitClient(repo.Root), "main");
        var snapshot = await scanner.ReadAsync(
            settings.WorktreesRoot, includeSerena: false, CancellationToken.None);
        var entry = snapshot.Worktrees.Single(item => !item.IsDefault);

        await Assert.That(settings.WorktreesRoot).IsEqualTo(customRoot);
        await Assert.That(entry.IsForeign).IsFalse();
        await Assert.That(entry.State).IsEqualTo(WorktreeState.CanClose);
    }

    private static async Task<WorktreeEntry> ReadOnlyWorktreeAsync(WorktreeScanner scanner, TempGitRepo repo)
    {
        var snapshot = await scanner.ReadAsync(repo.WorktreesRoot, includeSerena: false, CancellationToken.None);
        return snapshot.Worktrees.Single(worktree => !worktree.IsDefault);
    }
}
