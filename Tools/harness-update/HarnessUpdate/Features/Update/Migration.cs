namespace HarnessUpdate.Features.Update;

/// <summary>Разовые удаления при переходе на новый харнесс.</summary>
public static class Migration
{
    static readonly string[] LegacyPaths =
    [
        "Tools/serena-dotnet",
        "Tools/add-copyright",
        "Tools/worktree/Worktree",
        "Tools/worktree/Worktree.Tests",
        "Tools/worktree/worktree.slnx",
        "Tools/worktree/global.json",
        ".config/dotnet-tools.json",
        "Tools/md/Md",
        "Tools/md/Md.Tests",
        "Tools/md/md.slnx",
        "Tools/md/global.json",
        "Tools/text-eol/TextEol",
        "Tools/text-eol/TextEol.Tests",
        "Tools/text-eol/TextEol.slnx",
        "Tools/text-eol/global.json",
        "Tools/ps-utf8-bom/PsUtf8Bom",
        "Tools/ps-utf8-bom/PsUtf8Bom.Tests",
        "Tools/ps-utf8-bom/ps-utf8-bom.slnx",
        "Tools/ps-utf8-bom/global.json",
        "Tools/console-utf8/ConsoleUtf8",
        "Tools/console-utf8/ConsoleUtf8.Tests",
        "Tools/console-utf8/console-utf8.slnx",
        "Tools/console-utf8/global.json",
        "Tools/fetch-source/FetchSource",
        "Tools/fetch-source/FetchSource.Tests",
        "Tools/fetch-source/fetch-source.slnx",
        "Tools/fetch-source/global.json",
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
