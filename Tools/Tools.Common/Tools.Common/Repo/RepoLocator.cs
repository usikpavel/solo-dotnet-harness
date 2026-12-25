namespace Tools.Common.Repo;

/// <summary>
/// Поиск корня репозитория вверх от каталога по маркеру-файлу. Нужен инструментам, которые обязаны
/// работать в своём дереве независимо от текущего каталога процесса (текущий каталог может быть другим).
/// </summary>
public static class RepoLocator
{
    public static string? Find(string startDirectory, string marker)
    {
        var directory = new DirectoryInfo(startDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, marker)))
                return directory.FullName;

            directory = directory.Parent;
        }

        return null;
    }

    /// <summary>Корень дерева, из которого запущен инструмент: exe лежит внутри него.</summary>
    public static string? FindFromExe(string marker)
        => Find(AppContext.BaseDirectory, marker);

    /// <summary>
    /// Корень дерева, в котором работает агент: сначала от текущего каталога (worktree задачи), затем от exe.
    /// Иначе инструмент, запущенный из worktree, молча читает основное дерево.
    /// </summary>
    public static string? FindNearby(string marker)
        => Find(Directory.GetCurrentDirectory(), marker) ?? FindFromExe(marker);

    /// <summary>
    /// Корень для инструмента: `--repo` — явный приоритет, иначе от каталога exe. Текущий каталог не
    /// участвует: у агента он может указывать на основное дерево, хотя инструмент запущен из worktree.
    /// </summary>
    public static string? Resolve(string? repo, string exeDirectory, string marker)
        => repo is { Length: > 0 }
            ? Path.GetFullPath(repo)
            : Find(exeDirectory, marker);
}
