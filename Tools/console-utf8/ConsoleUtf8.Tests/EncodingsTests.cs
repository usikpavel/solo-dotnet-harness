using System.Text;
using ConsoleUtf8.Features.Capture;
using TUnit.Assertions;
using TUnit.Core;

namespace ConsoleUtf8.Tests;

public sealed class EncodingsTests
{
    [Test]
    public async Task Detects_Utf8_Without_Bom()
    {
        var bytes = Encoding.UTF8.GetBytes("Привет");

        await Assert.That(Encodings.Detect(bytes)).IsEqualTo("utf8");
    }

    [Test]
    public async Task Detects_Utf8_With_Bom()
    {
        var bytes = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes("Привет")).ToArray();

        await Assert.That(Encodings.Detect(bytes)).IsEqualTo("utf8bom");
    }

    [Test]
    public async Task Detects_Utf16_By_Bom()
    {
        var bytes = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("Привет")).ToArray();

        await Assert.That(Encodings.Detect(bytes)).IsEqualTo("utf16");
    }

    [Test]
    public async Task Falls_Back_To_Cp866_For_Console_Bytes()
    {
        // «Привет» в CP866 — байты, которые strict UTF-8 не принимает
        byte[] bytes = [0x8F, 0xE0, 0xA8, 0xA2, 0xA5, 0xE2];

        await Assert.That(Encodings.Detect(bytes)).IsEqualTo("cp866");
    }

    [Test]
    public async Task Decodes_Cp1251_By_Name()
    {
        byte[] bytes = [0xCF, 0xF0, 0xE8, 0xE2, 0xE5, 0xF2];

        await Assert.That(Encodings.ByName("cp1251").GetString(bytes)).IsEqualTo("Привет");
    }

    [Test]
    public async Task Unknown_Encoding_Throws()
    {
        var thrown = false;
        try
        {
            Encodings.ByName("koi8-r");
        }
        catch (ArgumentException)
        {
            thrown = true;
        }

        await Assert.That(thrown).IsTrue();
    }
}
