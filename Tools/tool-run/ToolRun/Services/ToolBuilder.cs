using System.Diagnostics;
using System.Text;
using Tools.Common.Processes;
using Tools.Common.Repo;

namespace ToolRun.Services;

/// <summary>
/// Сборка одного проекта инструмента. `PLATFORM` снимается: Comate ставит `saas`, и без этого
/// сборка уходит в `bin\saas`. Mutex на путь проекта — чтобы два параллельных запуска не собирали
/// один и тот же проект одновременно.
/// </summary>
internal static class ToolBuilder
{
  /// <summary>
  /// Узлов MSBuild на сборку: замер 204 показал, что 3 — предел пользы на нашем решении, а каждый
  /// лишний узел держит ~150 МБ простоя.
  /// </summary>
  const int MaxCpuCount = 3;

  /// <summary>
  /// Признаки занятого файла: MSBuild повторяет копирование десять раз и сдаётся (`MSB3027`), копия не
  /// прошла (`MSB3021`) — в тексте «is locked by» или «being used by another process».
  /// </summary>
  static readonly string[] LockMarkers =
  [
    "MSB3026",
    "MSB3027",
    "is locked by",
    "being used by another process",
  ];

  public static BuildOutcome Build(ToolProject project)
  {
    // Мьютекс один на все инструменты: у них общий Tools.Common, и две параллельные сборки
    // (прокси и UI при старте студии) валят друг другу CSC — CS2012 (задача 214.9).
    using var mutex = new Mutex(false, BuildMutexName);
    try
    {
      mutex.WaitOne();
    }
    catch (AbandonedMutexException)
    {
      // Предыдущий держатель упал — мьютекс перешёл к нам, это нормально.
    }

    try
    {
      Console.WriteLine($"[tool-run] {project.AssemblyName}: сборка (исходники новее exe)");

      // контейнер дерева: в него вступает только сборка, запускатор остаётся снаружи (204). Положив внутрь
      // себя, запускатор гас бы вместе со своим же контейнером: `KILL_ON_JOB_CLOSE` срабатывает, когда
      // прокси контейнер не держит, — и запуск инструмента не начинался вовсе.
      using var job = HoldTreeJob(project);

      var startInfo = new ProcessStartInfo("dotnet")
      {
        UseShellExecute = false,
        WorkingDirectory = project.Directory,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
      };
      startInfo.ArgumentList.Add("build");
      startInfo.ArgumentList.Add(project.ProjectFile);
      startInfo.ArgumentList.Add("-c");
      startInfo.ArgumentList.Add("Release");
      startInfo.ArgumentList.Add("-nologo");
      startInfo.ArgumentList.Add("-v:q");
      startInfo.ArgumentList.Add("-maxcpucount:" + MaxCpuCount.ToString());
      // занятый файл — ошибка сразу, без десяти повторов копирования по секунде (задача 49)
      startInfo.ArgumentList.Add("-p:CopyRetryCount=0");
      startInfo.Environment.Remove("PLATFORM");

      using var process = Process.Start(startInfo)
        ?? throw new InvalidOperationException("не удалось запустить dotnet build");

      if (job is not null && !job.TryAssign(process.Id, out var assignError))
        Console.WriteLine($"[tool-run] {project.AssemblyName}: сборка вне контейнера дерева ({assignError}) — узлы сборки останутся в системе");

      // Вывод сборки повторяем как есть: он нужен агенту, но текст ещё и разбирается на «файл занят».
      var output = new StringBuilder();
      process.OutputDataReceived += (_, line) => Echo(line.Data, output, error: false);
      process.ErrorDataReceived += (_, line) => Echo(line.Data, output, error: true);
      process.BeginOutputReadLine();
      process.BeginErrorReadLine();
      process.WaitForExit();

      return new BuildOutcome(process.ExitCode, LockedFiles(output.ToString()));
    }
    finally
    {
      mutex.ReleaseMutex();
    }
  }

  /// <summary>
  /// Взять контейнер дерева (задача 204), не вступая в него: держит его прокси, а сборка лишь кладёт туда
  /// себя (`TryAssign`). Контейнера нет (прокси не запущен) — создаём и держим до конца сборки: узлы MSBuild
  /// умирают вместе с ним, запускатор и запускаемый следом инструмент остаются снаружи.
  /// </summary>
  static TreeJob? HoldTreeJob(ToolProject project)
  {
    var root = RepoLocator.Find(project.Directory);
    if (root is null)
    {
      Console.WriteLine($"[tool-run] {project.AssemblyName}: корень дерева не найден — узлы сборки останутся в системе");
      return null;
    }

    var job = TreeJob.TryHold(root, out var error);
    if (job is null)
      Console.WriteLine($"[tool-run] {project.AssemblyName}: контейнер дерева не создан ({error}) — узлы сборки останутся в системе");

    return job;
  }

  /// <summary>Сборка упала на занятом файле — запускатор останавливается с явной ошибкой (задача 49).</summary>
  internal static bool LockedFiles(string output)
  {
    foreach (var marker in LockMarkers)
    {
      if (output.Contains(marker, StringComparison.OrdinalIgnoreCase))
        return true;
    }

    return false;
  }

  /// <summary>Строка сборки уходит в консоль и копится в буфер — по нему разбирается причина отказа.</summary>
  static void Echo(string? line, StringBuilder sink, bool error)
  {
    if (line is null)
      return;

    lock (sink)
      sink.AppendLine(line);

    if (error)
      Console.Error.WriteLine(line);
    else
      Console.WriteLine(line);
  }

  const string BuildMutexName = "Local\\tool-run-build";
}
