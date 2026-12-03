using System.Text.RegularExpressions;
using Worktree.Common;

namespace Worktree.Features.Start;

public enum BuildStatus
{
    Ok,
    PartialCom,
    Failed,
    Skipped,
}

/// <summary>Результат сборки дерева: код dotnet-build и строки ошибок.</summary>
public sealed record BuildReport(BuildStatus Status, int ExitCode, IReadOnlyList<string> Errors);

/// <summary>Текст состояния сборки для вывода и `--json`.</summary>
public static class BuildStatusText
{
    public static string ToText(BuildStatus status) => status switch
    {
        BuildStatus.Ok => "ok",
        BuildStatus.PartialCom => "partial-com (COM-проекты собираются только в VS)",
        BuildStatus.Failed => "failed",
        BuildStatus.Skipped => "skipped",
        _ => status.ToString(),
    };
}

/// <summary>
/// Сборка дерева до первого вызова Serena: инстанс, поднятый до сборки, держит битую модель и отдаёт
/// ложные CS0246. Собираем через `Tools/dotnet-build` самого дерева. COM-проекты из консоли не
/// собираются (MSB4803) — это ожидаемое состояние, а не провал.
/// </summary>
public sealed class TreeBuilder
{
    private static readonly Regex ErrorLine = new(@":\s*error\s+[A-Z]+\d{3,}", RegexOptions.Compiled);

    public async Task<BuildReport> BuildAsync(string worktreePath, CancellationToken cancellationToken)
    {
        var launcher = Path.Combine(worktreePath, "Tools", "dotnet-build", "run.cmd");
        if (!File.Exists(launcher))
        {
            return new BuildReport(BuildStatus.Skipped, -1, [$"не найден {launcher}"]);
        }

        var result = await ProcessRunner.RunAsync(
            "cmd.exe", ["/d", "/c", launcher, "build"], worktreePath, cancellationToken);

        var lines = (result.StdOut + "\n" + result.StdErr)
            .Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Where(line => line.Length > 0)
            .ToList();

        var errors = lines
            .Where(line => ErrorLine.IsMatch(line))
            .Distinct(StringComparer.Ordinal)
            .Take(40)
            .ToList();

        if (result.ExitCode == 0)
        {
            return new BuildReport(BuildStatus.Ok, 0, []);
        }

        var partialCom = errors.Count > 0
                         && errors.All(line => line.Contains("MSB4803", StringComparison.Ordinal));

        return new BuildReport(
            partialCom ? BuildStatus.PartialCom : BuildStatus.Failed,
            result.ExitCode,
            errors.Count > 0 ? errors : lines.TakeLast(10).ToList());
    }
}
