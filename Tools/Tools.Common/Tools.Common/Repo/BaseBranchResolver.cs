namespace Tools.Common.Repo;

/// <summary>
/// Ветка — база задач и сравнений («влито», behind, --changed): явный `--base` сильнее настройки проекта,
/// `baseBranch` из `harness.json` сильнее значения по умолчанию `dev`.
/// </summary>
public static class BaseBranchResolver
{
    public const string Default = "dev";

    public static string Resolve(string repoRoot, string? explicitBase)
    {
        if (!string.IsNullOrWhiteSpace(explicitBase))
            return explicitBase.Trim();

        var configured = HarnessSettings.Load(repoRoot).BaseBranch;
        return string.IsNullOrWhiteSpace(configured) ? Default : configured.Trim();
    }
}
