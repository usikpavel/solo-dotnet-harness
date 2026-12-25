using System.Diagnostics;
using TUnit.Assertions;
using TUnit.Core;
using Tools.Common.Commands;

namespace Tools.Common.Tests;

/// <summary>
/// Пороги внешней команды: молчание гасится по бездействию, живой прогресс — по общему пределу; вывод
/// идёт построчно, stdin закрыт, ошибка несёт последние строки; `RunToolAsync` управляет запретом сборки.
/// </summary>
public sealed class CommandRunnerTests
{
    [Test]
    public async Task Silent_Command_Is_Killed_By_Idle_Timeout()
    {
        using var temp = new TempDirectory();
        var marker = Path.Combine(temp.Path, "alive.txt");
        // метка появится, только если процесс дожил до конца: пинг 5 секунд, затем запись
        var command = $"ping -n 6 127.0.0.1 >nul & echo alive> \"{marker}\"";
        var limits = new CommandLimits(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30));

        var exception = await Assert.ThrowsAsync<CommandTimeoutException>(
            () => CommandRunner.RunAsync(
                "cmd.exe", ["/d", "/c", command], temp.Path, CancellationToken.None, limits));

        await Assert.That(exception.Kind).IsEqualTo(CommandTimeoutKind.Idle);
        await Assert.That(exception.LastLines).IsEqualTo("(вывода не было)");
        await Task.Delay(TimeSpan.FromSeconds(5));
        await Assert.That(File.Exists(marker)).IsFalse();
    }

    [Test]
    public async Task Chatty_Command_Is_Stopped_By_Total_Timeout()
    {
        using var temp = new TempDirectory();
        var lines = new List<string>();
        // строка в секунду: idle 2,5 с не срабатывает, общий предел 4 с — срабатывает
        const string command = "for /l %i in (1,1,120) do @(echo tick & ping -n 2 127.0.0.1 >nul)";
        var limits = new CommandLimits(TimeSpan.FromSeconds(2.5), TimeSpan.FromSeconds(4));
        var clock = Stopwatch.StartNew();

        var exception = await Assert.ThrowsAsync<CommandTimeoutException>(
            () => CommandRunner.RunAsync(
                "cmd.exe",
                ["/d", "/c", command],
                temp.Path,
                CancellationToken.None,
                limits,
                line =>
                {
                    lock (lines) lines.Add(line.Trim());
                }));

        bool sawTick;
        lock (lines) sawTick = lines.Contains("tick");
        await Assert.That(exception.Kind).IsEqualTo(CommandTimeoutKind.Total);
        await Assert.That(clock.Elapsed).IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(3.5));
        await Assert.That(clock.Elapsed).IsLessThan(TimeSpan.FromSeconds(15));
        await Assert.That(sawTick).IsTrue();
        await Assert.That(exception.LastLines.Contains("tick", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task Output_Is_Streamed_Line_By_Line()
    {
        using var temp = new TempDirectory();
        var lines = new List<string>();

        var result = await CommandRunner.RunAsync(
            "cmd.exe",
            ["/d", "/c", "echo one & echo two & echo three"],
            temp.Path,
            CancellationToken.None,
            onLine: line =>
            {
                lock (lines) lines.Add(line.Trim());
            });

        List<string> seen;
        lock (lines) seen = [.. lines];

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(seen.Contains("one")).IsTrue();
        await Assert.That(seen.Contains("two")).IsTrue();
        await Assert.That(seen.Contains("three")).IsTrue();
        await Assert.That(result.StandardOutput.Contains("three", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task Closed_Stdin_Does_Not_Wait_For_Input()
    {
        using var temp = new TempDirectory();
        var limits = new CommandLimits(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10));
        var clock = Stopwatch.StartNew();

        // `set /p` читает stdin; при закрытом stdin получает EOF и завершается, а не ждёт ввода
        await CommandRunner.RunAsync(
            "cmd.exe", ["/d", "/c", "set /p value=prompt:"], temp.Path, CancellationToken.None, limits);

        await Assert.That(clock.Elapsed).IsLessThan(TimeSpan.FromSeconds(5));
    }

    [Test]
    public async Task RunTool_without_build_forbids_building()
    {
        using var temp = new TempDirectory();
        temp.Write(@"fake\run.cmd", "@echo off\r\necho nobuild=%TOOLRUN_NOBUILD%\r\n");

        var result = await CommandRunner.RunToolAsync(
            System.IO.Path.Combine(temp.Path, "fake"), [], CancellationToken.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.StandardOutput.Trim()).IsEqualTo("nobuild=1");
    }

    [Test]
    [NotInParallel]
    public async Task RunTool_with_build_removes_inherited_nobuild()
    {
        var previous = Environment.GetEnvironmentVariable("TOOLRUN_NOBUILD");
        Environment.SetEnvironmentVariable("TOOLRUN_NOBUILD", "1");
        try
        {
            using var temp = new TempDirectory();
            temp.Write(@"fake\run.cmd", "@echo off\r\necho nobuild=%TOOLRUN_NOBUILD%\r\n");

            // наследованный запрет (так тесты запускает Tools\check) не отменяет явный шаг build (задача 78)
            var result = await CommandRunner.RunToolAsync(
                System.IO.Path.Combine(temp.Path, "fake"), [], CancellationToken.None, build: true);

            await Assert.That(result.Succeeded).IsTrue();
            await Assert.That(result.StandardOutput.Trim()).IsEqualTo("nobuild=");
        }
        finally
        {
            Environment.SetEnvironmentVariable("TOOLRUN_NOBUILD", previous);
        }
    }
}
