using System.Text;

namespace ExportGithub.Features.Export;

/// <summary>Отчёт экспорта: пишется рядом с каталогом, не внутрь него.</summary>
public static class ExportReport
{
    public static string Render(ExportResult result)
    {
        var lines = new List<string>
        {
            $"export-github: {result.OutPath}",
            $"ref: {result.Ref}",
            $"source-commit: {result.SourceCommit}",
            $"initial-commit: {result.InitialCommit ?? "—"}",
            $"files: {result.Files}",
            $"excluded: {result.Excluded}",
            $"stoplist: {result.StoplistTerms} term(s)",
        };

        if (result.Problems.Count > 0)
        {
            lines.Add("problems:");
            lines.AddRange(result.Problems.Select(problem => $"  - {problem}"));
        }

        if (result.Checks.Count > 0)
        {
            lines.Add("checks:");
            lines.AddRange(result.Checks.Select(check =>
                $"  - {check.Name}: {(check.Ok ? "ok" : "FAIL")} — {check.Detail}"));
        }

        lines.Add($"report: {result.ReportPath}");
        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    public static void Write(ExportResult result)
        => File.WriteAllText(result.ReportPath, Render(result), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
}
