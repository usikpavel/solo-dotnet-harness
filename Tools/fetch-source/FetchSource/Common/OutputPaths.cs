namespace FetchSource.Common;

/// <summary>
/// Каталог инструмента и каталог результатов. Каталог задаёт `run.cmd` переменной
/// `FETCH_SOURCE_HOME`; без неё — поднимаемся на четыре уровня от `bin/Release/net10.0`.
/// </summary>
public sealed record OutputPaths(string Home)
{
    public string OutDir
    {
        get
        {
            var directory = Path.Combine(Home, ".out");
            Directory.CreateDirectory(directory);
            return directory;
        }
    }

    public static OutputPaths Resolve()
    {
        var configured = Environment.GetEnvironmentVariable("FETCH_SOURCE_HOME");
        var home = string.IsNullOrWhiteSpace(configured)
            ? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."))
            : Path.GetFullPath(configured);

        return new OutputPaths(home);
    }
}
