using TextEol.Cli;
using TUnit.Assertions;
using TUnit.Core;

namespace TextEol.Tests;

public sealed class CommandNameCollisionTests
{
    [Test]
    public async Task Path_With_Same_File_Name_Is_Taken()
    {
        var path = CommandNameCollision.PathTakenAsCommandName(["Tools\\text-eol", "-List"], "text-eol");

        await Assert.That(path).IsEqualTo("Tools\\text-eol");
    }

    [Test]
    public async Task Absolute_Path_With_Same_File_Name_Is_Taken()
    {
        var directory = Path.Combine(Path.GetTempPath(), "text-eol");

        var path = CommandNameCollision.PathTakenAsCommandName([directory], "text-eol");

        await Assert.That(path).IsEqualTo(directory);
    }

    [Test]
    public async Task Other_Path_Is_Not_Taken()
    {
        var path = CommandNameCollision.PathTakenAsCommandName(["Tools", "-List"], "text-eol");

        await Assert.That(path).IsNull();
    }

    [Test]
    public async Task Name_With_Extension_Is_Not_Taken()
    {
        // System.CommandLine сверяет имя файла без снятия расширения: `text-eol.exe` — обычный путь.
        var path = CommandNameCollision.PathTakenAsCommandName(["text-eol.exe"], "text-eol");

        await Assert.That(path).IsNull();
    }

    [Test]
    public async Task Empty_Arguments_Are_Not_Taken()
    {
        var path = CommandNameCollision.PathTakenAsCommandName([], "text-eol");

        await Assert.That(path).IsNull();
    }
}
