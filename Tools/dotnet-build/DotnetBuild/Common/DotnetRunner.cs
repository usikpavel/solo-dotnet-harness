using System.Diagnostics;
using System.Text;
using Tools.Common.Processes;

namespace DotnetBuild.Common;

/// <summary>Что осталось от `dotnet`: код возврата и строки вывода (stdout и stderr вместе).</summary>
public sealed record RunResult(int ExitCode, IReadOnlyList<string> Lines);

/// <summary>
/// Запуск `dotnet`: в stdout агент видит только отобранные строки, полный вывод — в файле лога.
/// Перед запуском инструмент вступает в контейнер дерева (задача 204), поэтому узлы MSBuild, сервер
/// MSBuild и `VBCSCompiler` рождаются внутри него и умирают вместе с деревом, а не висят после закрытия
/// студии. Контейнера нет (прокси не запущен) — создаём свой: узлы умрут вместе с этим процессом.
/// </summary>
public static class DotnetRunner
{
    /// <summary>
    /// Узлов MSBuild на сборку. Замер 204 (`Source Code.slnx`, 43 проекта, 12 ядер, `-t:Rebuild`):
    /// 1 узел — 40–44 с, 2 — 36–38 с, 3 — 38–40 с, 6 — 42 с, 12 — 48–54 с. Больше трёх не ускоряет,
    /// но держит лишнюю память (каждый узел ~150 МБ).
    /// </summary>
    const int MaxCpuCount = 3;

    static readonly object JobGate = new();
    static TreeJob? _job;

    /// <param name="maxCpuCount">
    /// Добавить `-maxcpucount`: это ключ MSBuild, а не `dotnet run`. Для запуска приложения тестов MTP — `false`.
    /// </param>
    public static RunResult Run(
        string root,
        IReadOnlyList<string> arguments,
        string? logFile = null,
        bool maxCpuCount = true)
    {
        JoinTreeJob(root);

        var all = new List<string>(arguments);
        if (maxCpuCount)
            all.Add("-maxcpucount:" + MaxCpuCount.ToString());
        Console.WriteLine("> dotnet " + string.Join(' ', all));

        var startInfo = new ProcessStartInfo
        {
            FileName = "dotnet",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = Environment.CurrentDirectory,
        };
        foreach (var argument in all)
            startInfo.ArgumentList.Add(argument);

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("dotnet did not start");
        var lines = new List<string>();

        process.OutputDataReceived += (_, args) => Add(lines, args.Data);
        process.ErrorDataReceived += (_, args) => Add(lines, args.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();

        AdoptCompilerServer();

        if (!string.IsNullOrWhiteSpace(logFile))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(logFile))!);
            File.WriteAllLines(logFile, lines, new UTF8Encoding(false));
        }

        return new RunResult(process.ExitCode, lines);
    }

    /// <summary>
    /// Контейнер дерева — один на процесс: `all` собирает проекты в цикле, и узлы должны пережить
    /// отдельную сборку, чтобы следующая их переиспользовала. Дескриптор не закрываем: его закроет выход.
    /// </summary>
    static void JoinTreeJob(string root)
    {
        lock (JobGate)
        {
            if (_job is not null)
                return;

            _job = TreeJob.TryJoin(root, out var error);
            if (_job is null)
                Console.WriteLine($"[dotnet-build] контейнер дерева не создан ({error}): узлы сборки останутся в системе");
        }
    }

    /// <summary>
    /// Компилятор Roslyn запускается отцепленно и переживает сборку. Забираем его в контейнер **окна**:
    /// он общий на пользователя, значит и контейнер у него окно, а не дерево — закрытие дерева не должно
    /// гасить компилятор, которым пользуется сборка в другом дереве (задача 204.1). Контейнера окна нет
    /// (прокси не запущен) — не трогаем: переиспользование сохраняется, хвост доживёт до таймаута простоя.
    /// </summary>
    static void AdoptCompilerServer()
    {
        using var window = TreeJob.TryOpenNamed(TreeJob.WindowName, out _);
        window?.Adopt("VBCSCompiler");
    }

    static void Add(List<string> lines, string? line)
    {
        if (line is null)
            return;

        lock (lines)
            lines.Add(line);
    }
}
