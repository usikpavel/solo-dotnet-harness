namespace ToolRun.Services;

/// <summary>Свежесть бинарника: время exe против самого нового исходника.</summary>
internal sealed record FreshnessReport(
  bool Stale,
  string Executable,
  DateTime ExecutableTime,
  string? NewestSource,
  DateTime NewestSourceTime,
  int StaticSourceCount);

/// <summary>Исходник инструмента: код/проект или файл статики под `wwwroot`; проект — для поиска копии в выводе.</summary>
internal sealed record SourceFile(string Path, bool IsStatic, string ProjectDirectory);

/// <summary>Самый новый исходник инструмента: путь и время правки (UTC).</summary>
internal sealed record SourceStamp(string Path, DateTime Time);

/// <summary>
/// Сравнивает самый новый файл вывода (exe и скопированная статика) с самым новым исходником
/// инструмента **и его ссылок на другие проекты** (у `worktree` это `Tools/issues/Issues`):
/// код — по расширению, всё под `wwwroot/**` — без разбора расширений. Только чтение: перебор имён
/// и `mtime`, без `dotnet build` (сборка даже без изменений стоит 3–4,5 с).
/// </summary>
internal static class SourceFreshness
{
  static readonly string[] SourceExtensions = [".cs", ".csproj", ".props", ".targets", ".resx", ".razor"];
  static readonly string[] SkippedDirectories = ["bin", "obj", ".git", "node_modules", "Temp"];
  const string StaticDirectory = "wwwroot";

  public static FreshnessReport Check(ToolProject project, string executable)
  {
    var sources = SourceFiles(project).ToList();
    var newest = Newest(sources);

    var executableTime = File.GetLastWriteTimeUtc(executable);
    // Сборка не перелинковывает exe ради одной статики, а копирует её в вывод с исходным `mtime`,
    // поэтому свежесть — по exe и скопированным файлам статики. Служебные файлы вывода
    // (`deps.json`, `.runtimeconfig.json`) в оценке не участвуют: частично упавшая сборка их
    // обновляет, а exe и DLL ссылок остаются старыми — такой вывод нельзя считать свежим
    // (задача 201).
    var outputTime = NewestOutputTime(
      Path.GetDirectoryName(executable)!,
      executableTime,
      sources.Where(file => file.IsStatic),
      Closure(project).Select(reference => reference.AssemblyName));
    return new FreshnessReport(
      newest is null || newest.Time > outputTime,
      executable,
      executableTime,
      newest?.Path,
      newest?.Time ?? DateTime.MinValue,
      sources.Count(file => file.IsStatic));
  }

  /// <summary>Самый новый исходник — без exe: нужен `self-check`, когда бинарника ещё нет.</summary>
  public static SourceStamp? NewestSource(ToolProject project) => Newest(SourceFiles(project).ToList());

  static SourceStamp? Newest(IReadOnlyList<SourceFile> sources) => sources
    .Select(file => new SourceStamp(file.Path, File.GetLastWriteTimeUtc(file.Path)))
    .OrderByDescending(stamp => stamp.Time)
    .FirstOrDefault();

  /// <summary>
  /// Код и проект — по расширению, статика — всё под `wwwroot/**`: она копируется в вывод целиком,
  /// и расширение у неё любое (`js`, `css`, `svg`, `woff`, картинки).
  /// </summary>
  static IEnumerable<SourceFile> SourceFiles(ToolProject project)
  {
    foreach (var current in Closure(project))
    {
      foreach (var file in Directory.EnumerateFiles(current.Directory, "*", SearchOption.AllDirectories))
      {
        var segments = Path.GetRelativePath(current.Directory, file).Split(Path.DirectorySeparatorChar);
        if (IsSkipped(segments))
          continue;

        var isStatic = segments.Contains(StaticDirectory, StringComparer.OrdinalIgnoreCase);
        if (!isStatic && !SourceExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
          continue;

        yield return new SourceFile(file, isStatic, current.Directory);
      }

      // объявленные Content/None с CopyToOutputDirectory: их правка тоже требует пересборки (задача 207)
      foreach (var content in current.ContentFiles)
        if (File.Exists(content))
          yield return new SourceFile(content, true, current.Directory);
    }

    foreach (var shared in SharedBuildFiles(project.Directory))
      yield return new SourceFile(shared, false, project.Directory);
  }

  /// <summary>
  /// Самый новый файл вывода, который зависит от исходников: exe и копии статики проекта. Остальные
  /// файлы вывода (`deps.json`, `.runtimeconfig.json`) не учитываются: их обновляет и частично упавшая
  /// сборка, из-за чего старый exe со старыми DLL выглядел свежим (задача 201).
  /// </summary>
  static DateTime NewestOutputTime(
    string directory,
    DateTime executableTime,
    IEnumerable<SourceFile> staticSources,
    IEnumerable<string> closureAssemblies)
  {
    // exe не перелинковывается, когда меняется только код ссылки: свежесть смотрим и по DLL замыкания
    var newest = executableTime;
    foreach (var assembly in closureAssemblies)
    {
      var library = Path.Combine(directory, assembly + ".dll");
      if (!File.Exists(library))
        continue;

      var libraryTime = File.GetLastWriteTimeUtc(library);
      if (libraryTime > newest)
        newest = libraryTime;
    }

    foreach (var source in staticSources)
    {
      var copied = Path.Combine(directory, Path.GetRelativePath(source.ProjectDirectory, source.Path));
      if (!File.Exists(copied))
        continue;

      var time = File.GetLastWriteTimeUtc(copied);
      if (time > newest)
        newest = time;
    }

    return newest;
  }

  /// <summary>Замыкание `ProjectReference`: ссылка тянет свои исходники и свои ссылки.</summary>
  static IEnumerable<ToolProject> Closure(ToolProject project)
  {
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var queue = new Queue<ToolProject>([project]);
    while (queue.Count > 0)
    {
      var current = queue.Dequeue();
      if (!seen.Add(current.ProjectFile))
        continue;

      yield return current;

      foreach (var reference in current.ProjectReferences)
      {
        if (File.Exists(reference))
          queue.Enqueue(ToolProjectLocator.Load(reference));
      }
    }
  }

  /// <summary>Файлы, общие для всех проектов репозитория: их правка тоже делает exe устаревшим.</summary>
  static IEnumerable<string> SharedBuildFiles(string projectDirectory)
  {
    var root = FindRepositoryRoot(projectDirectory);
    if (root is null)
      yield break;

    foreach (var name in new[] { "global.json", "Directory.Build.props", "Directory.Build.targets", ".editorconfig" })
    {
      var path = Path.Combine(root, name);
      if (File.Exists(path))
        yield return path;
    }
  }

  static string? FindRepositoryRoot(string directory)
  {
    var current = new DirectoryInfo(directory);
    while (current is not null)
    {
      if (File.Exists(Path.Combine(current.FullName, "AGENTS.md")))
        return current.FullName;

      current = current.Parent;
    }

    return null;
  }

  static bool IsSkipped(string[] relativeSegments) =>
    relativeSegments.Any(segment => SkippedDirectories.Contains(segment, StringComparer.OrdinalIgnoreCase));
}
