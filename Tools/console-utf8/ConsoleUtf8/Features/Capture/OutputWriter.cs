using System.Text;

namespace ConsoleUtf8.Features.Capture;

/// <summary>Куда инструмент кладёт UTF-8-файлы: каталог `.out` рядом с каталогом инструмента.</summary>
public static class OutputPaths
{
    // run.cmd передаёт каталог инструмента: путь от exe зависит от раскладки bin/obj.
    static readonly string Home = ResolveHome();

    public static string OutDir => Ensure(Path.Combine(Home, ".out"));
    public static string Stdout => Path.Combine(OutDir, "stdout.txt");
    public static string Stderr => Path.Combine(OutDir, "stderr.txt");
    public static string Suspect => Path.Combine(OutDir, "suspect.txt");

    /// <summary>Корень репозитория: вверх от каталога инструмента до `AGENTS.md`.</summary>
    public static string RepoRoot => ResolveRepoRoot();

    /// <summary>Файл профиля `suspect` в корне репозитория; отсутствует — действует профиль по умолчанию.</summary>
    public static string Profile => Path.Combine(RepoRoot, ".console-utf8.json");

    static string ResolveHome()
    {
        var configured = Environment.GetEnvironmentVariable("CONSOLE_UTF8_HOME");
        if (!string.IsNullOrWhiteSpace(configured))
            return Path.GetFullPath(configured);

        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
    }

    static string ResolveRepoRoot()
    {
        var directory = new DirectoryInfo(Home);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
            directory = directory.Parent;

        return directory?.FullName ?? Home;
    }

    static string Ensure(string directory)
    {
        Directory.CreateDirectory(directory);
        return directory;
    }
}

/// <summary>Запись захваченных байтов в UTF-8-файл без BOM: файл агент читает встроенным чтением.</summary>
public static class OutputWriter
{
    static readonly UTF8Encoding NoBom = new(false);

    public static string Write(string path, byte[] bytes, string encoding)
    {
        var text = bytes.Length == 0 ? string.Empty : Encodings.ByName(encoding).GetString(bytes);
        if (text.Length > 0 && text[0] == '\uFEFF')
            text = text[1..];

        return WriteText(path, text);
    }

    public static string WriteText(string path, string text)
    {
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, NoBom.GetBytes(text));
        return full;
    }
}
