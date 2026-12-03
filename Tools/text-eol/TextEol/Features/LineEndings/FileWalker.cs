namespace TextEol.Features.LineEndings;

/// <summary>
/// Обход файлов: явный файл или каталог рекурсивно. Каталоги из <c>SkippedDirectories</c> —
/// служебные, сборки, окружений и тяжёлых данных — не обходятся; явно переданный файл берётся всегда,
/// кроме файла <c>.git</c> — в рабочем дереве это указатель на каталог git, а не текст.
/// </summary>
public static class FileWalker
{
    static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git",
        "bin",
        "obj",
        ".vs",
        ".out",
        "node_modules",
        "TestResults",
        ".venv",
        "venv",
        "__pycache__",
        ".mypy_cache",
        ".pytest_cache",
        "checkpoints",
        "upstream",
        "Output",
        "Temp",
    };

    public static IReadOnlyList<string> Collect(string path)
    {
        var root = Path.GetFullPath(path);
        if (File.Exists(root))
            return IsGitPointer(root) ? [] : [root];

        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException($"Путь не найден: {path}.");

        var files = new List<string>();
        Walk(root, files);
        files.Sort(StringComparer.OrdinalIgnoreCase);
        return files;
    }

    static void Walk(string directory, List<string> files)
    {
        foreach (var file in Directory.EnumerateFiles(directory))
        {
            if (!IsGitPointer(file))
                files.Add(file);
        }

        foreach (var subdirectory in Directory.EnumerateDirectories(directory))
        {
            if (SkippedDirectories.Contains(Path.GetFileName(subdirectory)))
                continue;
            Walk(subdirectory, files);
        }
    }

    /// <summary>Файл `.git` в рабочем дереве — указатель на каталог git, а не текст для правки.</summary>
    static bool IsGitPointer(string path)
        => string.Equals(Path.GetFileName(path), ".git", StringComparison.OrdinalIgnoreCase);
}
