using Tools.Common.Repo;

namespace Tools.Harness;

/// <summary>
/// Поиск корня дерева харнесса: маркер — `AGENTS.md`. Переносимый поиск живёт в `Tools.Common.Repo.RepoLocator`
/// и требует маркер параметром; здесь — соглашение харнесса.
/// </summary>
public static class HarnessRepo
{
    public const string Marker = "AGENTS.md";

    public static string? Find(string startDirectory) => RepoLocator.Find(startDirectory, Marker);

    public static string? FindFromExe() => RepoLocator.FindFromExe(Marker);

    public static string? FindNearby() => RepoLocator.FindNearby(Marker);

    public static string? Resolve(string? repo, string exeDirectory) => RepoLocator.Resolve(repo, exeDirectory, Marker);
}
