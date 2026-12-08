using System.Text.Json;

namespace Worktree.Common;

/// <summary>
/// Настройки инструмента: appsettings.json рядом с exe, аргументы командной строки их переопределяют.
/// Пустой <see cref="WorktreesRoot"/> означает «соседний каталог .&lt;репозиторий&gt; worktrees».
/// </summary>
public sealed record WorktreeSettings
{
    public string WorktreesRoot { get; init; } = "";

    public string BaseBranch { get; init; } = "dev";

    public static WorktreeSettings Load(string? sharedLocalDirectory = null)
        => LoadFrom(AppContext.BaseDirectory, sharedLocalDirectory);

    /// <summary>
    /// Настройки дерева, из которого запущен инструмент. Из рабочего дерева задачи общий локальный файл
    /// основного дерева тоже читается: машино-специфичный корень деревьев действует во всех деревьях.
    /// </summary>
    internal static WorktreeSettings LoadForTree(
        string exeDirectory,
        string treeRoot,
        string? defaultTreeRoot)
        => LoadFrom(exeDirectory, SharedLocalDirectory(exeDirectory, treeRoot, defaultTreeRoot));

    /// <summary>
    /// Каталог общих локальных настроек: тот же относительный путь от корня основного дерева, что и
    /// каталог exe в текущем дереве. Из основного дерева и вне дерева — null.
    /// </summary>
    internal static string? SharedLocalDirectory(
        string exeDirectory,
        string treeRoot,
        string? defaultTreeRoot)
    {
        if (defaultTreeRoot is null || IsSamePath(treeRoot, defaultTreeRoot))
            return null;

        var exe = Path.TrimEndingDirectorySeparator(Path.GetFullPath(exeDirectory));
        var tree = Path.TrimEndingDirectorySeparator(Path.GetFullPath(treeRoot));
        var relative = Path.GetRelativePath(tree, exe);
        if (relative == "."
            || relative.StartsWith("..", StringComparison.Ordinal)
            || Path.IsPathRooted(relative))
        {
            return null;
        }

        return Path.Combine(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(defaultTreeRoot)),
            relative);
    }

    /// <summary>
    /// Читает `appsettings.json` и поверх него `appsettings.Local.json`: локальный файл не в git и
    /// переопределяет только непустые поля. Машино-специфичный корень деревьев живёт там.
    /// Общий локальный файл (основного дерева) применяется первым — свой файл дерева задачи приоритетнее.
    /// </summary>
    internal static WorktreeSettings LoadFrom(string directory, string? sharedLocalDirectory = null)
    {
        var settings = Read(Path.Combine(directory, "appsettings.json")) ?? new WorktreeSettings();

        if (sharedLocalDirectory is not null)
        {
            settings = Apply(settings, Read(Path.Combine(sharedLocalDirectory, "appsettings.Local.json")));
        }

        return Apply(settings, Read(Path.Combine(directory, "appsettings.Local.json")));
    }

    static WorktreeSettings Apply(WorktreeSettings settings, WorktreeSettings? local)
    {
        if (local is null)
            return settings;

        return settings with
        {
            WorktreesRoot = string.IsNullOrWhiteSpace(local.WorktreesRoot)
                ? settings.WorktreesRoot
                : local.WorktreesRoot,
            BaseBranch = string.IsNullOrWhiteSpace(local.BaseBranch)
                ? settings.BaseBranch
                : local.BaseBranch,
        };
    }

    static bool IsSamePath(string left, string right)
        => Path.TrimEndingDirectorySeparator(Path.GetFullPath(left))
            .Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)), StringComparison.OrdinalIgnoreCase);

    static WorktreeSettings? Read(string path)
    {
        if (!File.Exists(path))
            return null;

        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        return JsonSerializer.Deserialize<WorktreeSettings>(File.ReadAllText(path), options);
    }

    /// <summary>
    /// Корень рабочих деревьев по умолчанию — соседний каталог «.&lt;имя репозитория&gt; worktrees»:
    /// <repo> → .<repo> worktrees. Путь не хардкодим: он следует за
    /// расположением репозитория. Конкретный проект переопределяет корень в `appsettings.json`.
    /// </summary>
    public static string DefaultWorktreesRoot(string defaultTreePath)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(defaultTreePath));
        var parent = Path.GetDirectoryName(path)
            ?? throw new DirectoryNotFoundException($"не удалось определить родительский каталог для {path}");

        return Path.Combine(parent, "." + Path.GetFileName(path) + " worktrees");
    }
}
