using System.Diagnostics;
using System.Text;

namespace Issues.Tests;

/// <summary>Временный git-репозиторий с рабочими деревьями — для тестов индекса по нескольким деревьям.</summary>
internal sealed class TempGitRepo : IDisposable
{
    private readonly List<string> worktrees = [];

    public TempGitRepo(string branch = "main")
    {
        Root = Path.Combine(Path.GetTempPath(), "issues-git-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        Git("init", "-b", branch);
        Git("config", "user.email", "tests@example.com");
        Git("config", "user.name", "issues tests");
    }

    public string Root { get; }

    public void Write(string relativePath, string content)
    {
        var path = Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, new UTF8Encoding(false));
    }

    public void Commit(string message) => CommitIn(Root, message);

    public void CommitIn(string directory, string message)
    {
        GitIn(directory, "add", "-A");
        GitIn(directory, "commit", "-m", message);
    }

    public string AddWorktree(string branch, string name)
    {
        var parent = Path.GetDirectoryName(Root)!;
        var path = Path.Combine(parent, $"{name}-{Guid.NewGuid().ToString("N")[..8]}");
        Git("worktree", "add", "-b", branch, path);
        worktrees.Add(path);
        return path;
    }

    public void Git(params string[] args) => GitIn(Root, args);

    public void GitIn(string directory, params string[] args) => OutputIn(directory, args);

    /// <summary>Вывод git в основном дереве — для проверок в тестах (лог, status).</summary>
    public string GitOutput(params string[] args) => OutputIn(Root, args);

    /// <summary>Вывод git в указанном дереве — проверка, что перенос не тронул соседние деревья.</summary>
    public string GitOutputIn(string directory, params string[] args) => OutputIn(directory, args);

    private static string OutputIn(string directory, string[] args)
    {
        var psi = new ProcessStartInfo("git")
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Не удалось запустить git.");
        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {string.Join(' ', args)}: {stderr.Trim()} {stdout.Trim()}");
        }

        return stdout;
    }

    public void Dispose()
    {
        foreach (var path in worktrees)
        {
            DeleteQuietly(path);
        }

        DeleteQuietly(Root);
    }

    private static void DeleteQuietly(string path)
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
            // Временный каталог: не смогли удалить — не повод валить тест.
        }
        catch (UnauthorizedAccessException)
        {
            // То же самое.
        }
    }
}
