namespace ToolRun.Services;

/// <summary>
/// Где лежит exe инструмента. Сначала — обычный путь `bin\Release\&lt;tfm&gt;\&lt;AssemblyName&gt;.exe`;
/// если его нет (другая платформа, RID, `AppendPlatformToOutputPath`) — поиск по `bin\Release`.
/// </summary>
internal static class ExecutableLocator
{
  public static string? Find(ToolProject project)
  {
    var conventional = Path.Combine(
      project.Directory, "bin", "Release", project.TargetFramework, project.AssemblyName + ".exe");
    if (File.Exists(conventional))
      return conventional;

    // Comate ставит PLATFORM=saas — тогда сборка лежит в bin\saas\Release, а не в bin\Release.
    var binaries = Path.Combine(project.Directory, "bin");
    if (!Directory.Exists(binaries))
      return null;

    return Directory
      .EnumerateFiles(binaries, project.AssemblyName + ".exe", SearchOption.AllDirectories)
      .FirstOrDefault();
  }

  public static string Require(ToolProject project) =>
    Find(project) ?? throw new InvalidOperationException(
      $"после сборки не найден {project.AssemblyName}.exe в {Path.Combine(project.Directory, "bin", "Release")}");
}
