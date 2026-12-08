using System.Text.Json;
using Tools.Common.Text;
using Worktree.Common;

namespace Worktree.Features.Status;

/// <summary>Ответ прокси о живых инстансах Serena.</summary>
public sealed record SerenaStatus(bool Available, IReadOnlyList<SerenaInstance> Instances, string? Error);

/// <summary>Результат вызова CLI прокси: доступность, код и потоки.</summary>
public sealed record SerenaRun(bool Available, int ExitCode, string StdOut, string StdErr, string? Error);

/// <summary>
/// Вызовы CLI прокси (`status --json`, `prune`) через обёртку `Tools/serena-proxy/run.cmd`.
/// Обёртка запускает глобальный `serena-mcp-proxy`; таблицу `status` не разбираем: путь инстанса —
/// последняя колонка, и её разбор ломается на пробелах.
/// </summary>
public sealed class SerenaClient(string proxyLauncher)
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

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
                $"serena-mcp-proxy status: код {run.ExitCode}: {run.StdErr.Trim()}");
        }

        var text = JsonPayload.Extract(run.StdOut);
        if (text is null)
        {
            return new SerenaStatus(false, [], "serena-mcp-proxy status не вернул JSON");
        }

        try
        {
            var instances = JsonSerializer.Deserialize<List<SerenaInstance>>(text, Options) ?? [];
            return new SerenaStatus(true, instances, null);
        }
        catch (JsonException ex)
        {
            return new SerenaStatus(false, [], $"не удалось разобрать `serena-mcp-proxy status --json`: {ex.Message}");
        }
    }

    /// <summary>Вызов команды прокси через обёртку; обёртка сама находит глобальный тул.</summary>
    public async Task<SerenaRun> RunAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(proxyLauncher))
        {
            return new SerenaRun(false, -1, "", "", $"не найден {proxyLauncher}");
        }

        var directory = Path.GetDirectoryName(proxyLauncher) ?? ".";
        var cmdArguments = new List<string> { "/d", "/c", proxyLauncher };
        cmdArguments.AddRange(arguments);
        var result = await ProcessRunner.RunAsync("cmd.exe", cmdArguments, directory, cancellationToken);
        return new SerenaRun(true, result.ExitCode, result.StdOut, result.StdErr, null);
    }
}
