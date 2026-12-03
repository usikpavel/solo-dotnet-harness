using Tools.Common.Text;

namespace Issues.Features.Move;

/// <summary>
/// Ссылки **на** перемещённый файл из других задач того же дерева. После `git mv` старый путь перестаёт
/// существовать, поэтому такие ссылки пересобираются от каталога своего файла к новому пути.
/// </summary>
public static class InboundLinks
{
    /// <summary>Изменённый файл: полный путь, путь от корня дерева (через `/`) и исходный текст для отката.</summary>
    public sealed record ChangedFile(string FullPath, string RelativePath, string Text, bool HasBom);

    /// <summary>
    /// Переписать ссылки во всех `Issues/**/*.md` дерева, кроме самого перемещаемого файла.
    /// Возвращает изменённые файлы — их пути надо добавить в коммит переезда.
    /// </summary>
    public static IReadOnlyList<ChangedFile> RewriteTree(string treePath, string oldFullPath, string newFullPath)
    {
        var issuesDirectory = Path.Combine(treePath, "Issues");
        if (!Directory.Exists(issuesDirectory))
            return [];

        var oldFull = Path.GetFullPath(oldFullPath);
        var changed = new List<ChangedFile>();
        foreach (var file in Directory.EnumerateFiles(issuesDirectory, "*.md", SearchOption.AllDirectories))
        {
            if (string.Equals(Path.GetFullPath(file), oldFull, StringComparison.Ordinal))
                continue;

            var (text, hasBom) = Utf8TextFile.Read(file);
            var updated = RelativeLinks.RewriteInbound(text, Path.GetDirectoryName(file)!, oldFull, newFullPath);
            if (string.Equals(updated, text, StringComparison.Ordinal))
                continue;

            Utf8TextFile.Write(file, updated, hasBom);
            changed.Add(new ChangedFile(
                file,
                Path.GetRelativePath(treePath, file).Replace(Path.DirectorySeparatorChar, '/'),
                text,
                hasBom));
        }

        return changed;
    }

    /// <summary>Откат: вернуть исходный текст, если коммит переезда не удался.</summary>
    public static void Restore(IReadOnlyList<ChangedFile> changed)
    {
        foreach (var file in changed)
            Utf8TextFile.Write(file.FullPath, file.Text, file.HasBom);
    }
}
