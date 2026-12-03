using Tools.Common.Repo;

namespace Uml.Common;

/// <summary>
/// Каталог инструмента в своём дереве: версия PlantUML и конфиг лежат рядом с исходниками, а не рядом
/// с exe, — иначе после сборки пришлось бы копировать их в `bin/`.
/// </summary>
public static class ToolPaths
{
    public static string ToolDirectory()
    {
        var root = RepoLocator.FindFromExe()
            ?? throw new InvalidOperationException("корень репозитория не найден: выше exe нет AGENTS.md");
        return Path.Combine(root, "Tools", "uml");
    }
}
