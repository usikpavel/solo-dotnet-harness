namespace ToolRun.Services;

/// <summary>Строки состояния зависимостей для `--check`.</summary>
internal static class DependencyReport
{
  public static void Print(IReadOnlyList<DependencyState> dependencies)
  {
    foreach (var dependency in dependencies)
      Console.WriteLine(
        $"dependency={dependency.Project.AssemblyName} exe={dependency.Executable ?? "(нет)"} fresh={(dependency.Stale ? "false" : "true")}");
  }
}
