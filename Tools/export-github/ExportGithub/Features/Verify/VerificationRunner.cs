using Microsoft.Extensions.Logging;
using Tools.Common.Commands;

namespace ExportGithub.Features.Verify;

/// <summary>Проверки внутри собранного экспорта: единый `Tools/check` репозитория.</summary>
public sealed class VerificationRunner(ILogger logger)
{
    public async Task<IReadOnlyList<Export.VerificationOutcome>> RunAsync(
        string root,
        CancellationToken cancellationToken)
    {
        var check = Path.Combine(root, "Tools", "check");
        if (!File.Exists(Path.Combine(check, "run.cmd")))
            return [new("check", false, "Tools/check/run.cmd не найден")];

        logger.LogInformation("verify: Tools/check — старт");
        var result = await CommandRunner.RunToolAsync(
            check, ["--base", "main"], cancellationToken, root, build: true);
        return
        [
            new(
                "check",
                result.Succeeded,
                result.Succeeded ? "зелёный" : LastLine(result)),
        ];
    }

    static string LastLine(ToolResult result)
    {
        var text = string.IsNullOrWhiteSpace(result.StandardError) ? result.StandardOutput : result.StandardError;
        var lines = text.Trim().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return lines.Length == 0 ? $"код {result.ExitCode}" : lines[^1].Trim();
    }
}
