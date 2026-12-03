using ExportGithub.Features.Export.Dto;

namespace ExportGithub.Features.Export;

/// <summary>Предусловия публикации в готовом дереве: обязательные файлы и чистый стоп-лист.</summary>
public static class Preconditions
{
    const int MaxReportedFindings = 20;

    public static IReadOnlyList<string> Check(
        string root,
        ExportManifestDto manifest,
        IReadOnlyList<ContentFinding> findings)
    {
        var problems = new List<string>();

        foreach (var required in manifest.RequiredFiles)
        {
            if (!File.Exists(Path.Combine(root, required)))
                problems.Add($"нет обязательного файла: {required}");
        }

        foreach (var finding in findings.Take(MaxReportedFindings))
            problems.Add($"{finding.File}:{finding.Line}: {finding.Rule}: {finding.Fragment}");

        if (findings.Count > MaxReportedFindings)
            problems.Add($"… ещё {findings.Count - MaxReportedFindings} находок");

        return problems;
    }
}
