using ToolRun.Services;
using Tools.Common.Repo;
using Tools.Common.Text;

ConsoleOutput.Utf8();

if (SelfCheck.IsSelfCheck(args))
  return SelfCheckCommand(args);

LaunchOptions options;
try
{
  options = LaunchOptions.Parse(args);
}
catch (ArgumentException exception)
{
  Console.Error.WriteLine($"tool-run: {exception.Message}");
  return 1;
}

try
{
  var repositoryRoot = RepoLocator.Find(Directory.GetCurrentDirectory())
    ?? throw new InvalidOperationException("корень репозитория не найден — запускатор должен стоять в дереве репозитория");
  var project = ToolProjectLocator.Resolve(options.Tool, repositoryRoot);
  var executable = ExecutableLocator.Find(project);
  var freshness = executable is null ? null : SourceFreshness.Check(project, executable);
  var stale = freshness is null || freshness.Stale;

  // зависимости (например, клон `serena-dotnet` у прокси) проверяем до основной сборки
  var dependencies = DependencyClosure(project)
    .Select(dependency =>
    {
      var dependencyExecutable = ExecutableLocator.Find(dependency);
      var dependencyFreshness = dependencyExecutable is null ? null : SourceFreshness.Check(dependency, dependencyExecutable);
      return new DependencyState(dependency, dependencyExecutable, dependencyFreshness);
    })
    .ToList();

  if (options.Check)
  {
    PrintCheck(project, freshness, stale, dependencies);
    return 0;
  }

  // собираем от листьев к корню: BFS-список идёт от прямых зависимостей к вложенным
  foreach (var dependency in dependencies.AsEnumerable().Reverse())
  {
    if (!dependency.Stale)
      continue;

    Console.WriteLine($"[tool-run] {dependency.Project.AssemblyName}: зависимость устарела — сборка");
    var dependencyOutcome = ToolBuilder.Build(dependency.Project);
    if (dependencyOutcome.ExitCode != 0
        && !FallBackToExisting(dependencyOutcome, dependency.Executable, dependency.Project.AssemblyName))
      return dependencyOutcome.ExitCode;
  }

  if (stale)
  {
    if (options.NoBuild || Environment.GetEnvironmentVariable("TOOLRUN_NOBUILD") == "1")
    {
      Console.Error.WriteLine($"[tool-run] {project.AssemblyName}: exe устарел, запускаю как есть (--no-build)");
    }
    else if (executable is not null && IsLocked(executable))
    {
      // сборку поверх запущенного exe делать бессмысленно: MSBuild будет 10 раз ждать по секунде
      Console.Error.WriteLine($"[tool-run] {project.AssemblyName}: exe занят запущенным процессом — работаю на старой сборке");
    }
    else
    {
      var outcome = ToolBuilder.Build(project);
      if (outcome.ExitCode != 0)
      {
        if (!FallBackToExisting(outcome, executable, project.AssemblyName))
          return outcome.ExitCode;
      }
      else
      {
        executable = ExecutableLocator.Require(project);
      }
    }
  }

  if (options.BuildOnly)
    return 0;

  return ToolRunner.Run(
    executable ?? throw new InvalidOperationException(
      $"exe не найден, а сборка отключена (--no-build): {project.AssemblyName}"),
    options.ToolArguments);
}
catch (Exception exception) when (exception is not OperationCanceledException)
{
  Console.Error.WriteLine($"tool-run: {exception.Message}");
  return 1;
}

// запущенный инструмент держит свой exe: сборка поверх него падает после 10 повторов MSBuild
static bool IsLocked(string path)
{
  try
  {
    using var stream = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    return false;
  }
  catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
  {
    return true;
  }
}

static IReadOnlyList<ToolProject> DependencyClosure(ToolProject project)
{
  var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { project.ProjectFile };
  var queue = new Queue<ToolProject>(project.Dependencies.Select(ToolProjectLocator.Load));
  var order = new List<ToolProject>();
  while (queue.Count > 0)
  {
    var current = queue.Dequeue();
    if (!seen.Add(current.ProjectFile))
      continue;

    order.Add(current);
    foreach (var nested in current.Dependencies)
      queue.Enqueue(ToolProjectLocator.Load(nested));
  }

  return order;
}

// Сборка упала на занятом exe (MSB3026/MSB3027): работаем существующим бинарником, как `run.cmd`,
// но предупреждаем явно — версия может быть старой (задача 211, решение A).
static bool FallBackToExisting(BuildOutcome outcome, string? executable, string assemblyName)
{
  if (!outcome.LockedFiles || executable is null)
    return false;

  Console.Error.WriteLine(
    $"[tool-run] {assemblyName}: exe занят другим процессом — сборка не обновилась, запускаю существующий exe");
  return true;
}

static void PrintCheck(
  ToolProject project,
  FreshnessReport? freshness,
  bool stale,
  IReadOnlyList<DependencyState> dependencies)
{
  Console.WriteLine($"tool={project.AssemblyName}");
  Console.WriteLine($"project={project.ProjectFile}");
  Console.WriteLine($"target={project.TargetFramework}");
  Console.WriteLine($"exe={freshness?.Executable ?? "(нет)"}");
  Console.WriteLine($"fresh={(stale ? "false" : "true")}");
  if (freshness is not null)
    Console.WriteLine($"static={freshness.StaticSourceCount} файлов статики в выводе");
  DependencyReport.Print(dependencies);
  if (freshness?.NewestSource is not null)
    Console.WriteLine($"newest-source={freshness.NewestSource} ({freshness.NewestSourceTime:yyyy-MM-dd HH:mm:ss} UTC)");
}

// `self-check`: один вопрос — один ответ. Код `2` — ошибка аргументов или своего проекта
// (за неверные аргументы запускатора в остальных ветках отвечает код `1`).
static int SelfCheckCommand(IReadOnlyList<string> args)
{
  try
  {
    var report = SelfCheck.Run(args, AppContext.BaseDirectory);
    Console.WriteLine(report.Line);
    return report.Fresh ? 0 : 1;
  }
  catch (Exception exception) when (exception is not OperationCanceledException)
  {
    Console.Error.WriteLine($"tool-run: {exception.Message}");
    return 2;
  }
}
