using System.Text;
using ConsoleUtf8.Features.Capture;
using ConsoleUtf8.Features.Capture.Cli;
using TUnit.Assertions;
using TUnit.Core;

namespace ConsoleUtf8.Tests;

public sealed class CommandLineTests
{
    [Test]
    public async Task Plain_Arguments_Are_Not_Quoted()
    {
        var line = CommandLine.Join(["git", "log", "--oneline", "-5"]);

        await Assert.That(line).IsEqualTo("git log --oneline -5");
    }

    [Test]
    public async Task Argument_With_Space_Stays_One_Token()
    {
        var line = CommandLine.Join(["git", "-C", @"d:\repo worktrees\215-console-utf8-quotes", "rev-parse"]);

        await Assert.That(line).IsEqualTo("git -C \"d:\\repo worktrees\\215-console-utf8-quotes\" rev-parse");
    }

    [Test]
    public async Task Empty_Argument_Keeps_Its_Place()
    {
        var line = CommandLine.Join(["echo", string.Empty, "tail"]);

        await Assert.That(line).IsEqualTo("echo \"\" tail");
    }

    [Test]
    public async Task Trailing_Backslash_Does_Not_Escape_Closing_Quote()
    {
        var line = CommandLine.Join(["echo", @"C:\dir with space\"]);

        await Assert.That(line).IsEqualTo("echo \"C:\\dir with space\\\\\"");
    }

    [Test]
    public async Task Shell_Metacharacters_Are_Inside_Quotes()
    {
        var line = CommandLine.Join(["echo", "a&b"]);

        await Assert.That(line).IsEqualTo("echo \"a&b\"");
    }

    [Test]
    public async Task Pipe_And_Percent_Are_Inside_Quotes()
    {
        var line = CommandLine.Join(["echo", "--format=%h|%ad|%s"]);

        await Assert.That(line).IsEqualTo("echo \"--format=%h|%ad|%s\"");
    }

    [Test]
    public async Task Path_With_Space_Reaches_Command_As_One_Argument()
    {
        var directory = Path.Combine(Path.GetTempPath(), "console-utf8 test " + Path.GetRandomFileName());
        Directory.CreateDirectory(directory);
        var marker = Path.Combine(directory, "marker.txt");
        File.WriteAllText(marker, "found");
        try
        {
            var capture = ProcessCapture.Run(CommandLine.Join(["type", marker]));

            var stdout = Encoding.UTF8.GetString(capture.StandardOutput).Trim();
            await Assert.That(capture.ExitCode).IsEqualTo(0);
            await Assert.That(stdout).IsEqualTo("found");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
