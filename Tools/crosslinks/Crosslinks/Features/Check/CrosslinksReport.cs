using Tools.Common.Text;

namespace Crosslinks.Features.Check;

/// <summary>Текстовый отчёт проверки: пары, находки и итог.</summary>
public static class CrosslinksReport
{
    public static string Render(CrosslinksResult result)
    {
        var lines = new List<string>
        {
            $"crosslinks: {result.CurrentRepo}",
        };

        foreach (var link in result.Links)
        {
            var failed = result.Findings.Any(finding =>
                finding.Consumer == link.Consumer && finding.Dependency == link.Dependency);
            lines.Add($"  {link.Consumer} -> {link.Dependency}: {(failed ? "FAIL" : "ok")}");
        }

        if (result.Findings.Count > 0)
        {
            lines.Add("findings:");
            foreach (var finding in result.Findings)
            {
                var location = finding.File is null
                    ? finding.Repository
                    : finding.Line is null
                        ? $"{finding.Repository}/{finding.File}"
                        : $"{finding.Repository}/{finding.File}:{finding.Line}";
                lines.Add($"  - {location}: {finding.Message}");
            }
        }

        lines.Add($"summary: {result.Links.Count} link(s), {result.Findings.Count} finding(s)");
        return ConsoleOutput.Lines(lines);
    }
}
