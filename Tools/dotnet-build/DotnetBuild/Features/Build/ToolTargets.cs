using DotnetBuild.Common;

namespace DotnetBuild.Features.Build;

/// <summary>
/// Проекты инструментов (`Tools/**`, кроме `*.Tests`) собирает их `run.cmd` через `Tools/tool-run`:
/// он учитывает статику `wwwroot/**` и собирает Release. Здесь такие цели отклоняются (задача `196`).
/// </summary>
public static class ToolTargets
{
    public const string Hint =
        "[dotnet-build] The tool builder keeps the exe fresh (code and wwwroot). Use -Force to build here anyway.";

    /// <summary>Строка отказа для цели под `Tools/`; null — цель собирать здесь можно.</summary>
    public static string? Refusal(RepoPaths paths, string project)
    {
        var full = Path.GetFullPath(project);
        var tools = Path.Combine(paths.Root, "Tools") + Path.DirectorySeparatorChar;
        if (!full.StartsWith(tools, StringComparison.OrdinalIgnoreCase))
            return null;

        if (Path.GetFileNameWithoutExtension(full).EndsWith(".Tests", StringComparison.OrdinalIgnoreCase))
            return null;

        var relative = Path.GetRelativePath(paths.Root, full);
        var segments = relative.Split(Path.DirectorySeparatorChar);
        var runCmd = segments.Length > 1
            ? Path.Combine("Tools", segments[1], "run.cmd")
            : Path.Combine("Tools", "run.cmd");

        return $"[dotnet-build] {relative}: Tools/ project - build it with its run.cmd -> {runCmd}";
    }
}
