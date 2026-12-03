using PsUtf8Bom.Cli;
using TUnit.Assertions;
using TUnit.Core;

namespace PsUtf8Bom.Tests;

public sealed class CommandNameCollisionTests
{
    [Test]
    public async Task Path_With_Same_File_Name_Is_Taken()
    {
        var path = CommandNameCollision.PathTakenAsCommandName(["Tools\\ps-utf8-bom", "-Check"], "ps-utf8-bom");

        await Assert.That(path).IsEqualTo("Tools\\ps-utf8-bom");
    }

    [Test]
    public async Task Other_Path_Is_Not_Taken()
    {
        var path = CommandNameCollision.PathTakenAsCommandName(["Tools", "-Check"], "ps-utf8-bom");

        await Assert.That(path).IsNull();
    }

    [Test]
    public async Task Name_With_Extension_Is_Not_Taken()
    {
        var path = CommandNameCollision.PathTakenAsCommandName(["ps-utf8-bom.exe"], "ps-utf8-bom");

        await Assert.That(path).IsNull();
    }
}
