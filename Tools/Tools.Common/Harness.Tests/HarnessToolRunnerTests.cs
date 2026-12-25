using TUnit.Assertions;
using TUnit.Core;
using Tools.Harness;

namespace Tools.Harness.Tests;

/// <summary>
/// Запуск `run.cmd` инструмента через слой харнесса: без build проверка не собирает инструмент,
/// а явный build снимает унаследованный запрет сборки.
/// </summary>
public sealed class HarnessToolRunnerTests
{
    [Test]
    public async Task RunTool_without_build_forbids_building()
    {
        using var temp = new TempDirectory();
        temp.Write(@"fake\run.cmd", "@echo off\r\necho nobuild=%TOOLRUN_NOBUILD%\r\n");

        var result = await HarnessToolRunner.RunToolAsync(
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
            var result = await HarnessToolRunner.RunToolAsync(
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
