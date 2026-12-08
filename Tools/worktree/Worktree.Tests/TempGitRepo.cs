using Worktree.Common;

namespace Worktree.Tests;

/// <summary>
/// Временный git-репозиторий для тестов: ветка main, один коммит, рабочее дерево — в соседнем
/// каталоге «.&lt;репозиторий&gt; worktrees» (так инструмент вычисляет корень по умолчанию).
/// </summary>
internal sealed class TempGitRepo : IDisposable
{
    public string Root { get; }

    public string WorktreesRoot { get; }

    public TempGitRepo()
    {
        Root = Path.Combine(Path.GetTempPath(), "worktree-tests", Guid.NewGuid().ToString("N"));
        WorktreesRoot = Path.Combine(
            Path.GetDirectoryName(Root)!,
            "." + Path.GetFileName(Root) + " worktrees");
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(WorktreesRoot);

        Git("init", "-b", "main");
        Git("config", "user.email", "test@example.com");
        Git("config", "user.name", "Worktree Tests");
        Git("config", "core.autocrlf", "false");
    }

    public void Write(string relativePath, string content)
    {
        var path = Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    public void Commit(string message)
    {
        Git("add", "-A");
        Git("commit", "-m", message);
    }

    public string CreateWorktree(string branch, string directoryName = "188-test")
    {
        var path = Path.Combine(WorktreesRoot, directoryName);
        Git("worktree", "add", "-b", branch, path, "main");
        return path;
    }

    public ProcessResult TryGit(params string[] arguments)
        => ProcessRunner.RunAsync("git", arguments, Root, CancellationToken.None).GetAwaiter().GetResult();

    public string Git(params string[] arguments)
    {
        var result = ProcessRunner
            .RunAsync("git", arguments, Root, CancellationToken.None)
            .GetAwaiter()
            .GetResult();

        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"git {string.Join(' ', arguments)} завершился с кодом {result.ExitCode}: {result.StdErr.Trim()}");
        }

        return result.StdOut;
    }

    public void Dispose()
    {
        TryDelete(WorktreesRoot);
        TryDelete(Root);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (IOException)
        {
            // Тестовый каталог остался — не повод валить остальные тесты.
        }
        catch (UnauthorizedAccessException)
        {
            // То же: файлы могут быть заняты процессом git.
        }
    }
}
