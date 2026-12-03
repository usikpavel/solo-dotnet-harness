namespace ExportGithub.Features.Export;

/// <summary>Входные данные экспорта: источник, ref, приёмник и режим проверок.</summary>
public sealed record ExportOptions(
    string RepoRoot,
    string Ref,
    string OutPath,
    bool Force,
    string Author,
    string ManifestPath,
    string StoplistPath,
    bool RunChecks);

/// <summary>Итог проверки внутри экспорта.</summary>
public sealed record VerificationOutcome(string Name, bool Ok, string Detail);

/// <summary>Итог экспорта: что получилось, какие проверки прошли и есть ли блокеры.</summary>
public sealed record ExportResult(
    string Ref,
    string SourceCommit,
    string? InitialCommit,
    string OutPath,
    string ReportPath,
    int Files,
    int Excluded,
    int StoplistTerms,
    IReadOnlyList<string> Problems,
    IReadOnlyList<VerificationOutcome> Checks)
{
    public bool Ok => Problems.Count == 0 && Checks.All(check => check.Ok);
}
