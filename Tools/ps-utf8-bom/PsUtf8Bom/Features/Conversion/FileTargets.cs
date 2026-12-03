namespace PsUtf8Bom.Features.Conversion;

/// <summary>Список файлов для обработки: явный файл или каталог по шаблону (с подкаталогами при recurse).</summary>
public static class FileTargets
{
    public static IReadOnlyList<string> Collect(string path, string filter, bool recurse)
    {
        var root = Path.GetFullPath(path);
        if (File.Exists(root))
            return [root];

        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException($"Путь не найден: {path}.");

        var search = recurse ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        return Directory.EnumerateFiles(root, filter, search)
            .OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
