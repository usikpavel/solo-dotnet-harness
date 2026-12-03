using System.Text.Json;
using Tools.Common.Text;
using Worktree.Common;

namespace Worktree.Features.Status;

/// <summary>Ответ прокси о живых инстансах Serena.</summary>
public sealed record SerenaStatus(bool Available, IReadOnlyList<SerenaInstance> Instances, string? Error);

/// <summary>Результат вызова CLI прокси: доступность, код и потоки.</summary>
public sealed record SerenaRun(bool Available, int ExitCode, string StdOut, string StdErr, string? Error);

/// <summary>
/// Вызовы CLI прокси (`status --json`, `prune`). Таблицу `status` не разбираем: путь инстанса —
/// последняя колонка, и её разбор ломается на пробелах. Прокси — владелец инстансов (задача 152).
/// </summary>
public sealed class SerenaClient(string proxyLauncher)
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private static readonly string[] BuiltProxyCandidates =
    [
        Path.Combine("bin", "Release", "net10.0", "serena-proxy.exe"),
        Path.Combine("bin", "saas", "Release", "net10.0", "serena-proxy.exe"),
        Path.Combine("bin", "Debug", "net10.0", "serena-proxy.exe"),
        Path.Combine("bin", "saas", "Debug", "net10.0", "serena-proxy.exe"),
    ];

    public async Task<SerenaStatus> ReadAsync(CancellationToken cancellationToken)
    {
        var run = await RunAsync(["status", "--json"], cancellationToken);
        if (!run.Available)
        {
            return new SerenaStatus(false, [], run.Error);
        }

        if (run.ExitCode != 0)
        {
            return new SerenaStatus(
                false,
                [],
                $"serena-proxy status: код {run.ExitCode}: {run.StdErr.Trim()}");
        }

        var text = JsonPayload.Extract(run.StdOut);
        if (text is null)
        {
            return new SerenaStatus(false, [], "serena-proxy status не вернул JSON");
        }

        try
        {
            var instances = JsonSerializer.Deserialize<List<SerenaInstance>>(text, Options) ?? [];
            return new SerenaStatus(true, instances, null);
        }
        catch (JsonException ex)
        {
            return new SerenaStatus(false, [], $"не удалось разобрать `serena-proxy status --json`: {ex.Message}");
        }
    }

    /// <summary>
    /// Вызов команды прокси. Собранный бинарник важнее run.cmd: run.cmd тянет за собой serena-dotnet,
    /// а `status` и `prune` в бэкенде не нуждаются. Нет бинарника — запускаем run.cmd, он соберёт сам.
    /// </summary>
    public async Task<SerenaRun> RunAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(proxyLauncher) ?? ".";
        var exe = FindBuiltProxy(directory);
        if (exe is null && !File.Exists(proxyLauncher))
        {
            return new SerenaRun(false, -1, "", "", $"не найден {proxyLauncher}");
        }

        ProcessResult result;
        if (exe is not null)
        {
            result = await ProcessRunner.RunAsync(exe, arguments, directory, cancellationToken);
        }
        else
        {
            var cmdArguments = new List<string> { "/d", "/c", proxyLauncher };
            cmdArguments.AddRange(arguments);
            result = await ProcessRunner.RunAsync("cmd.exe", cmdArguments, directory, cancellationToken);
        }

        return new SerenaRun(true, result.ExitCode, result.StdOut, result.StdErr, null);
    }

    private static string? FindBuiltProxy(string proxyDirectory)
        => BuiltProxyCandidates
            .Select(candidate => Path.Combine(proxyDirectory, candidate))
            .FirstOrDefault(File.Exists);
}
