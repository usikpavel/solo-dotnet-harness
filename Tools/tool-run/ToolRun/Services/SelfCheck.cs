namespace ToolRun.Services;

/// <summary>Ответ `self-check`: свой exe, самый новый исходник и вердикт свежести.</summary>
internal sealed record SelfCheckReport(
  string? Executable,
  DateTime? ExecutableTime,
  SourceStamp? NewestSource,
  bool Fresh)
{
  const string Absent = "(нет)";

  /// <summary>
  /// Одна строка с фиксированным порядком ключей: её разбирает агент, а не человек, поэтому формат
  /// стабилен, а время печатается ISO-8601 в UTC (`mtime` из файловой системы).
  /// </summary>
  public string Line =>
    $"self: exe={Executable ?? Absent} exe-time={Stamp(ExecutableTime)}"
    + $" newest-source={NewestSource?.Path ?? Absent} newest-time={Stamp(NewestSource?.Time)}"
    + $" fresh={(Fresh ? "true" : "false")}";

  static string Stamp(DateTime? time) =>
    time?.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss") ?? Absent;
}

/// <summary>
/// `self-check`: свежесть **своего** бинарника (`tool-run.exe`) относительно своих исходников и
/// замыкания ссылок (`ToolRun/**` + `Tools\Tools.Common\Tools.Common\**`). Ничего не собирает
/// и mutex не берёт: это диагностика состояния, а не запуск — вопрос «а сам запускатор свежий?»
/// раньше требовал ручного расчёта `mtime` (задача `198`).
/// </summary>
internal static class SelfCheck
{
  /// <summary>
  /// Грамматика распознаётся **до** разбора `каталог [флаги]`: иначе `self-check` был бы принят
  /// за каталог инструмента. Обе формы — `self-check` и `--self-check`.
  /// </summary>
  public static bool IsSelfCheck(IReadOnlyList<string> args) =>
    args.Count > 0 && args[0] is "self-check" or "--self-check";

  /// <summary>Отчёт по своему проекту. Аргументы после `self-check` не принимаются.</summary>
  public static SelfCheckReport Run(IReadOnlyList<string> args, string baseDirectory)
  {
    if (args.Count != 1)
      throw new ArgumentException("self-check не принимает аргументов: tool-run self-check");

    var project = SelfProject(baseDirectory);
    var executable = ExecutableLocator.Find(project);
    if (executable is null)
      return new SelfCheckReport(null, null, SourceFreshness.NewestSource(project), Fresh: false);

    var report = SourceFreshness.Check(project, executable);
    return new SelfCheckReport(
      report.Executable,
      report.ExecutableTime,
      report.NewestSource is null ? null : new SourceStamp(report.NewestSource, report.NewestSourceTime),
      Fresh: !report.Stale);
  }

  /// <summary>
  /// Свой проект — подъёмом от каталога запуска до первого каталога с `*.csproj` (тот же приём, что
  /// для целей: каталог → `*.csproj`): `AppContext.BaseDirectory` лежит в `ToolRun\bin\Release\net10.0`.
  /// </summary>
  static ToolProject SelfProject(string baseDirectory)
  {
    for (var current = new DirectoryInfo(baseDirectory); current is not null; current = current.Parent)
    {
      if (!current.Exists)
        continue;

      if (current.EnumerateFiles("*.csproj").Any())
        return ToolProjectLocator.Locate(current.FullName);
    }

    throw new InvalidOperationException($"не нашёл свой *.csproj выше каталога: {baseDirectory}");
  }
}
