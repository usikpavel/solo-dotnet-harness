namespace Crosslinks.Features.Check;

/// <summary>Находка проверки: в каком репозитории и файле не выполнено правило.</summary>
public sealed record CrosslinkFinding(
    string Consumer,
    string Dependency,
    string Repository,
    string? File,
    int? Line,
    string Message);

/// <summary>Итог проверки всех пар реестра.</summary>
public sealed record CrosslinksResult(
    string CurrentRepo,
    IReadOnlyList<RepositoryLink> Links,
    IReadOnlyList<CrosslinkFinding> Findings)
{
    public bool Ok => Findings.Count == 0;
}
