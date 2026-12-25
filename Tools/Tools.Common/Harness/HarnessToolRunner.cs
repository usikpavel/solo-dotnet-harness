using Tools.Common.Commands;

namespace Tools.Harness;

/// <summary>
/// Запуск `run.cmd` инструмента из каталога `Tools/`: управляет переменной `TOOLRUN_NOBUILD`,
/// чтобы проверочный запуск не собирал инструмент на ходу, а явный шаг build — собирал.
/// В переносимой `Tools.Common` остаётся только `CommandRunner.RunAsync`.
/// </summary>
public static class HarnessToolRunner
{
    public static Task<ToolResult> RunToolAsync(
        string toolDirectory,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken,
        string? workingDirectory = null,
        bool build = false)
    {
        var runCmd = Path.Combine(toolDirectory, "run.cmd");
        if (!File.Exists(runCmd))
            throw new FileNotFoundException($"не найден {runCmd}");

        // `/s /c` с явной кавычковой строкой: ArgumentList экранирует кавычки обратным слэшем,
        // а cmd.exe такого экранирования не понимает и рвёт путь с пробелами.
        var info = CommandRunner.Create("cmd.exe", workingDirectory);
        info.Arguments = $"/d /s /c \"\"{runCmd}\" {string.Join(' ', arguments.Select(Quote))}\"";

        // проверки не собирают инструменты: пересборка на ходу ждёт 10 секунд на занятом exe (задача 214.8).
        // Шаг build включает сборку явно — иначе в свежем дереве exe ещё нет. Наследованный запрет
        // сборки (например, тесты под Tools\check) снимаем: явный build важнее внешнего режима (задача 78).
        if (build)
            info.Environment.Remove("TOOLRUN_NOBUILD");
        else
            info.Environment["TOOLRUN_NOBUILD"] = "1";
        return CommandRunner.ExecuteAsync(info, cancellationToken, null, null);
    }

    static string Quote(string value) => $"\"{value}\"";
}
