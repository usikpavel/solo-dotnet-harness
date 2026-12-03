namespace ToolRun.Services;

/// <summary>
/// Аргументы запускатора: инструмент (имя, каталог, `.csproj` или `.exe`), его флаги и аргументы,
/// которые уходят самому инструменту. Грамматика сознательно разбирается вручную: запускатор не должен
/// толковать собственные ключи инструмента (`--limit`, `--help`, `--json`), поэтому всё после `--` идёт как есть.
/// </summary>
internal sealed record LaunchOptions(
  string Tool,
  bool NoBuild,
  bool Check,
  bool BuildOnly,
  IReadOnlyList<string> ToolArguments)
{
  public static LaunchOptions Parse(IReadOnlyList<string> args)
  {
    if (args.Count == 0 || args[0].StartsWith('-'))
      throw new ArgumentException(
        "укажите инструмент: tool-run <имя|каталог|.csproj|.exe> [--check] [--build] [--no-build] [-- аргументы инструмента]");

    var noBuild = false;
    var check = false;
    var buildOnly = false;
    var toolArguments = new List<string>();
    var index = 1;
    for (; index < args.Count; index++)
    {
      var argument = args[index];
      if (argument == "--")
      {
        index++;
        break;
      }

      if (argument == "--no-build")
      {
        noBuild = true;
        continue;
      }

      if (argument == "--check")
      {
        check = true;
        continue;
      }

      if (argument == "--build")
      {
        buildOnly = true;
        continue;
      }

      throw new ArgumentException(
        $"неизвестный ключ запускатора: {argument} (аргументы инструмента идут после --)");
    }

    for (; index < args.Count; index++)
      toolArguments.Add(args[index]);

    return new LaunchOptions(args[0], noBuild, check, buildOnly, toolArguments);
  }
}
