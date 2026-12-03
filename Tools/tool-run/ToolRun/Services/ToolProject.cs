using System.Xml.Linq;

namespace ToolRun.Services;

/// <summary>Проект инструмента: то, что запускатору нужно знать для сборки и поиска exe.</summary>
internal sealed record ToolProject(
  string ProjectFile,
  string OutputType,
  string AssemblyName,
  string TargetFramework,
  bool IsTestProject,
  IReadOnlyList<string> ProjectReferences,
  IReadOnlyList<string> Dependencies,
  IReadOnlyList<string> ContentFiles)
{
  public string Directory => Path.GetDirectoryName(ProjectFile)!;

  public bool IsExecutable => string.Equals(OutputType, "Exe", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Находит exe-проект инструмента. Реестр не нужен: путь приходит из `run.cmd` или из имени
/// (`tool-run md`), а параметры сборки лежат в самом `.csproj`.
/// </summary>
internal static class ToolProjectLocator
{
  static readonly string[] SkippedDirectories = ["bin", "obj", ".git", "node_modules", "Temp"];

  /// <summary>
  /// Первый аргумент запускатора: существующий путь (каталог, `.csproj`, `.exe`) или имя инструмента
  /// в `&lt;корень&gt;\Tools\&lt;имя&gt;`.
  /// </summary>
  public static ToolProject Resolve(string argument, string repositoryRoot)
  {
    if (Directory.Exists(argument))
      return Locate(argument);

    if (File.Exists(argument))
    {
      return Path.GetExtension(argument).ToLowerInvariant() switch
      {
        ".csproj" => Load(Path.GetFullPath(argument)),
        ".exe" => FromExecutable(Path.GetFullPath(argument)),
        _ => throw new InvalidOperationException($"ожидался каталог, .csproj или .exe: {argument}"),
      };
    }

    if (!argument.Contains(Path.DirectorySeparatorChar) && !argument.Contains(Path.AltDirectorySeparatorChar))
    {
      var toolDirectory = Path.Combine(repositoryRoot, "Tools", argument);
      if (Directory.Exists(toolDirectory))
        return Locate(toolDirectory);
    }

    throw new InvalidOperationException(
      $"инструмент не найден: {argument} (ни существующего пути, ни Tools\\{argument})");
  }

  public static ToolProject Locate(string toolDirectory)
  {
    if (!Directory.Exists(toolDirectory))
      throw new InvalidOperationException($"каталог инструмента не найден: {toolDirectory}");

    var candidates = EnumerateProjects(toolDirectory)
      .Select(Load)
      .Where(project => project.IsExecutable && !project.IsTestProject)
      .ToList();

    return candidates.Count switch
    {
      0 => throw new InvalidOperationException(
        $"в {toolDirectory} нет проекта с <OutputType>Exe</OutputType>"),
      1 => candidates[0],
      _ => throw new InvalidOperationException(
        $"в {toolDirectory} несколько exe-проектов — не могу выбрать: "
        + string.Join(", ", candidates.Select(candidate => Path.GetFileName(candidate.ProjectFile)))),
    };
  }

  public static ToolProject Load(string projectFile)
  {
    var document = XDocument.Load(projectFile);
    var root = document.Root ?? throw new InvalidOperationException($"пустой проект: {projectFile}");

    string? Property(string name) => root
      .Descendants()
      .Where(element => element.Name.LocalName == name)
      .Select(element => element.Value.Trim())
      .FirstOrDefault(value => value.Length > 0);

    var directory = Path.GetDirectoryName(projectFile)!;
    var targetFramework = Property("TargetFramework") ?? InheritedProperty(directory, "TargetFramework")
      ?? throw new InvalidOperationException(
        $"в {Path.GetFileName(projectFile)} нет <TargetFramework> (и в Directory.Build.props не нашёл)");

    return new ToolProject(
      Path.GetFullPath(projectFile),
      Property("OutputType") ?? "Library",
      Property("AssemblyName") ?? Path.GetFileNameWithoutExtension(projectFile),
      targetFramework,
      bool.TryParse(Property("IsTestProject"), out var isTest) && isTest,
      Includes(root, directory, "ProjectReference"),
      Includes(root, directory, "ToolDependency"),
      CopiedContent(root, directory));
  }

  /// <summary>Свойство из ближайшего `Directory.Build.props` вверх по дереву: у клона TFM задан только там.</summary>
  static string? InheritedProperty(string directory, string name)
  {
    for (var current = new DirectoryInfo(directory); current is not null; current = current.Parent)
    {
      var props = Path.Combine(current.FullName, "Directory.Build.props");
      if (!File.Exists(props))
        continue;

      var value = XDocument.Load(props).Root?
        .Descendants()
        .Where(element => element.Name.LocalName == name)
        .Select(element => element.Value.Trim())
        .FirstOrDefault(text => text.Length > 0);
      if (value is not null)
        return value;
    }

    return null;
  }

  static IReadOnlyList<string> Includes(XElement root, string directory, string itemName) => root
    .Descendants()
    .Where(element => element.Name.LocalName == itemName)
    .Select(element => (string?)element.Attribute("Include"))
    .Where(include => !string.IsNullOrWhiteSpace(include))
    .Select(include => Path.GetFullPath(Path.Combine(
      directory, include!.Replace('\\', Path.DirectorySeparatorChar))))
    .ToList();

  /// <summary>
  /// `Content`/`None`/`EmbeddedResource` с `CopyToOutputDirectory`: их правка тоже требует пересборки
  /// (у `worktree` так копируется `appsettings.json`). Glob — по правилам <see cref="ExpandGlob"/>.
  /// </summary>
  static IReadOnlyList<string> CopiedContent(XElement root, string directory) => root
    .Descendants()
    .Where(element => element.Name.LocalName is "Content" or "None" or "EmbeddedResource")
    .Where(element => element.Attribute("CopyToOutputDirectory") is not null
      || element.Elements().Any(metadata => metadata.Name.LocalName == "CopyToOutputDirectory"))
    .Select(element => (string?)element.Attribute("Include") ?? (string?)element.Attribute("Update"))
    .Where(include => !string.IsNullOrWhiteSpace(include))
    .SelectMany(include => ExpandGlob(directory, include!.Replace('\\', Path.DirectorySeparatorChar)))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToList();

  /// <summary>
  /// `Include` файлового элемента: без подстановок — сам файл, `*` — текущий уровень, `**` — рекурсивно
  /// от каталога перед ним (`wwwroot\**\*`, `templates\*.docx`).
  /// </summary>
  static IEnumerable<string> ExpandGlob(string baseDirectory, string pattern)
  {
    if (!pattern.Contains('*') && !pattern.Contains('?'))
    {
      yield return Path.GetFullPath(Path.Combine(baseDirectory, pattern));
      yield break;
    }

    var recursive = pattern.Contains("**");
    var directoryPart = (Path.GetDirectoryName(pattern) ?? "").Replace("**", "");
    var searchRoot = Path.GetFullPath(Path.Combine(baseDirectory, directoryPart));
    if (!Directory.Exists(searchRoot))
      yield break;

    var option = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
    foreach (var file in Directory.EnumerateFiles(searchRoot, Path.GetFileName(pattern), option))
      yield return Path.GetFullPath(file);
  }

  static ToolProject FromExecutable(string executable)
  {
    var name = Path.GetFileNameWithoutExtension(executable);
    for (var directory = new DirectoryInfo(Path.GetDirectoryName(executable)!);
      directory is not null;
      directory = directory.Parent)
    {
      var candidate = directory.EnumerateFiles("*.csproj")
        .FirstOrDefault(file => string.Equals(
          Load(file.FullName).AssemblyName, name, StringComparison.OrdinalIgnoreCase));
      if (candidate is not null)
        return Load(candidate.FullName);
    }

    throw new InvalidOperationException($"не нашёл .csproj для exe: {executable}");
  }

  static IEnumerable<string> EnumerateProjects(string directory)
  {
    foreach (var file in Directory.EnumerateFiles(directory, "*.csproj", SearchOption.AllDirectories))
    {
      if (IsUnderSkippedDirectory(directory, file))
        continue;

      if (Path.GetFileNameWithoutExtension(file).EndsWith(".Tests", StringComparison.OrdinalIgnoreCase))
        continue;

      yield return file;
    }
  }

  static bool IsUnderSkippedDirectory(string baseDirectory, string file)
  {
    var relative = Path.GetRelativePath(baseDirectory, file);
    return relative
      .Split(Path.DirectorySeparatorChar)
      .Any(segment => SkippedDirectories.Contains(segment, StringComparer.OrdinalIgnoreCase));
  }
}
