using Tools.Common.Repo;

namespace DotnetBuild.Common;

/// <summary>
/// Пути решения. Каталог инструмента передаёт `run.cmd` переменной `DOTNET_BUILD_HOME`;
/// всё остальное выводится из него, поэтому инструмент не зависит от текущего каталога.
/// </summary>
public sealed record RepoPaths(string Home, string Root, string SourceDir)
{
    public string Solution => HarnessSettings.SolutionPath(Root);

    public string OutDir => Path.Combine(Home, ".out");

    public string LogFile(string mode)
    {
        Directory.CreateDirectory(OutDir);
        return Path.Combine(OutDir, $"{mode}.log");
    }

    public static RepoPaths Resolve()
    {
        var configured = Environment.GetEnvironmentVariable("DOTNET_BUILD_HOME");
        var home = string.IsNullOrWhiteSpace(configured)
            ? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."))
            : Path.GetFullPath(configured);

        var root = Path.GetFullPath(Path.Combine(home, "..", ".."));
        return new RepoPaths(home, root, HarnessSettings.SourceRootPath(root));
    }
}
