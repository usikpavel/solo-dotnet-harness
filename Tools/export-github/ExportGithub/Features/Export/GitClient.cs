using System.Text.RegularExpressions;
using Tools.Common.Commands;

namespace ExportGithub.Features.Export;

/// <summary>Вызовы git: проверка ref, клон источника, новый репозиторий с одним коммитом.</summary>
public sealed class GitClient(string repoRoot)
{
    /// <summary>Корень основного дерева репозитория: из рабочего дерева задачи ведёт к каталогу проекта.</summary>
    public async Task<string> MainRepositoryRootAsync(CancellationToken cancellationToken)
    {
        var result = await CommandRunner.RunAsync(
            "git",
            ["-C", repoRoot, "rev-parse", "--git-common-dir"],
            repoRoot,
            cancellationToken);
        if (!result.Succeeded)
            throw new InvalidOperationException($"git rev-parse --git-common-dir: {Error(result)}");

        var common = result.StandardOutput.Trim().Replace('/', Path.DirectorySeparatorChar);
        var full = Path.IsPathRooted(common) ? common : Path.GetFullPath(Path.Combine(repoRoot, common));
        return Path.GetDirectoryName(full.TrimEnd(Path.DirectorySeparatorChar))
            ?? throw new InvalidOperationException($"не удалось определить корень репозитория: {common}");
    }

    public async Task<string> ResolveCommitAsync(string refName, CancellationToken cancellationToken)
    {
        var result = await CommandRunner.RunAsync(
            "git",
            ["-C", repoRoot, "rev-parse", "--verify", $"{refName}^{{commit}}"],
            repoRoot,
            cancellationToken);
        if (!result.Succeeded)
            throw new InvalidOperationException($"git rev-parse {refName}: {Error(result)}");

        return result.StandardOutput.Trim();
    }

    public async Task CloneAsync(string refName, string destination, CancellationToken cancellationToken)
    {
        var result = await CommandRunner.RunAsync(
            "git",
            ["clone", "--no-hardlinks", "--single-branch", "--branch", refName, repoRoot, destination],
            repoRoot,
            cancellationToken);
        if (!result.Succeeded)
            throw new InvalidOperationException($"git clone {refName}: {Error(result)}");
    }

    /// <summary>Новый репозиторий в экспорте: ветка main, один начальный коммит, чистое дерево.</summary>
    public async Task<(string Commit, int CommitCount, bool Clean)> InitializeAsync(
        string workTree,
        string author,
        CancellationToken cancellationToken)
    {
        var (name, email) = ParseAuthor(author);
        await MustAsync(["-C", workTree, "init", "-b", "main"], cancellationToken);
        await MustAsync(["-C", workTree, "add", "-A"], cancellationToken);
        await MustAsync(
            [
                "-C", workTree,
                "-c", $"user.name={name}",
                "-c", $"user.email={email}",
                "commit", "-m", "Initial commit",
            ],
            cancellationToken);

        var commit = await MustAsync(["-C", workTree, "rev-parse", "HEAD"], cancellationToken);
        var count = await MustAsync(["-C", workTree, "rev-list", "--count", "HEAD"], cancellationToken);
        var status = await MustAsync(["-C", workTree, "status", "--porcelain"], cancellationToken);
        return (
            commit.StandardOutput.Trim(),
            int.Parse(count.StandardOutput.Trim(), System.Globalization.CultureInfo.InvariantCulture),
            string.IsNullOrWhiteSpace(status.StandardOutput));
    }

    static (string Name, string Email) ParseAuthor(string author)
    {
        var match = Regex.Match(author, @"^(.+) <([^<>]+)>$");
        if (!match.Success)
            throw new InvalidOperationException($"автор должен быть в формате \"Имя <почта>\": {author}");

        return (match.Groups[1].Value.Trim(), match.Groups[2].Value.Trim());
    }

    async Task<ToolResult> MustAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var result = await CommandRunner.RunAsync("git", arguments, repoRoot, cancellationToken);
        if (!result.Succeeded)
            throw new InvalidOperationException($"git {string.Join(' ', arguments)}: {Error(result)}");

        return result;
    }

    static string Error(ToolResult result)
    {
        var text = string.IsNullOrWhiteSpace(result.StandardError) ? result.StandardOutput : result.StandardError;
        var lines = text.Trim().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return lines.Length == 0 ? $"код {result.ExitCode}" : lines[^1].Trim();
    }
}
