using Tools.Common.Text;

namespace Check.Features.Run;

/// <summary>
/// Текст сводки проверок: строка на проверку и итог. Отчёт собирается целиком и печатается одной
/// записью — иначе харнесс теряет хвост (задача 235).
/// </summary>
public static class CheckPrinter
{
    public static string Render(string repoRoot, string baseBranch, IReadOnlyList<CheckOutcome> outcomes)
    {
        var lines = new List<string> { $"check (repo: {repoRoot}, base: {baseBranch})" };
        lines.AddRange(outcomes.Select(outcome =>
            $"  {(outcome.Failed ? "FAIL" : "ok  ")}  {outcome.Name,-11} {outcome.Detail}"));

        var failed = outcomes.Count(outcome => outcome.Failed);
        lines.Add(failed == 0
            ? $"summary: {outcomes.Count} ok"
            : $"summary: {outcomes.Count - failed} ok, {failed} failed");

        return ConsoleOutput.Lines(lines);
    }
}
