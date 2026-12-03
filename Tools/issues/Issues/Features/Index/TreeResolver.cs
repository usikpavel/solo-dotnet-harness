namespace Issues.Features.Index;

/// <summary>
/// Выбор дерева по имени (`15-scripts-csharp-default`) или полному пути: путь печатают `status` и
/// `index`, и вставлять его в `--tree` удобнее, чем выводить короткое имя.
/// </summary>
public static class TreeResolver
{
    public static IndexTree? Find(IssueIndex index, string value)
    {
        var wanted = value.Trim().Trim('"');
        var byId = index.Trees.FirstOrDefault(tree =>
            string.Equals(tree.Id, wanted, StringComparison.OrdinalIgnoreCase));
        if (byId is not null)
            return byId;

        var path = TryFullPath(wanted);
        return path is null
            ? null
            : index.Trees.FirstOrDefault(tree =>
                string.Equals(Normalize(tree.Path), path, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Подсказка к ошибке: какие деревья есть.</summary>
    public static string Hint(IssueIndex index) =>
        $"укажите имя дерева или полный путь: {string.Join(", ", index.Trees.Select(tree => tree.Id))}";

    static string? TryFullPath(string value)
    {
        try
        {
            return Normalize(value);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}
