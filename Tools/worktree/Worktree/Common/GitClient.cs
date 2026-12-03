using Microsoft.Extensions.Logging;

namespace Worktree.Common;

/// <summary>Сбой git: команда вернула ненулевой код.</summary>
public sealed class GitException(string message) : Exception(message);

/// <summary>
/// Вызов git в заданном каталоге. Длинные пути и кириллица в именах файлов включены для каждого
/// вызова: worktree живёт в длинном пути, а `status --porcelain` иначе экранирует не-ASCII.
/// </summary>
public sealed class GitClient(string workingDirectory, ILogger? logger = null)
{
    public string WorkingDirectory { get; } = workingDirectory;

    public async Task<string> RunAsync(CancellationToken cancellationToken, params string[] arguments)
    {
        var result = await RunRawAsync(cancellationToken, arguments);
        if (result.ExitCode != 0)
        {
            throw new GitException(
                $"git {string.Join(' ', arguments)} завершился с кодом {result.ExitCode}: {result.StdErr.Trim()}");
        }

        return result.StdOut;
    }

    public Task<ProcessResult> TryRunAsync(CancellationToken cancellationToken, params string[] arguments)
        => RunRawAsync(cancellationToken, arguments);

    private async Task<ProcessResult> RunRawAsync(CancellationToken cancellationToken, string[] arguments)
    {
        var full = new List<string> { "-c", "core.longpaths=true", "-c", "core.quotepath=false" };
        full.AddRange(arguments);

        logger?.LogDebug("git {Arguments} (cwd {Directory})", string.Join(' ', full), WorkingDirectory);
        var result = await ProcessRunner.RunAsync("git", full, WorkingDirectory, cancellationToken);
        logger?.LogDebug("git exit {ExitCode}: {StdErr}", result.ExitCode, result.StdErr.Trim());

        return result;
    }
}
