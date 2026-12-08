namespace HarnessUpdate.Features.Update;

/// <summary>Разовые удаления при переходе на новый харнесс.</summary>
public static class Migration
{
    static readonly string[] LegacyPaths =
    [
        "Tools/serena-dotnet",
        "Tools/add-copyright",
        ".config/dotnet-tools.json",
    ];

    public static IEnumerable<string> Paths(string projectRoot)
    {
        foreach (var relative in LegacyPaths)
        {
            var path = Path.Combine(projectRoot, Planner.ToSystem(relative));
            if (File.Exists(path) || Directory.Exists(path))
                yield return relative;
        }
    }
}
