using System.Text;
using TUnit.Assertions;
using TUnit.Core;
using Tools.Common.Text;

namespace Tools.Common.Tests;

/// <summary>Чтение текста: BOM распознаётся, чужая кодировка — ошибка, а не тихая замена на `U+FFFD`.</summary>
public sealed class Utf8TextFileTests
{
    static byte[] WithBom(string text) =>
        new UTF8Encoding(true).GetPreamble().Concat(new UTF8Encoding(false).GetBytes(text)).ToArray();


    [Test]
    public async Task Read_Utf8WithoutBom_ReturnsText()
    {
        using var temp = new TempDirectory();
        var path = temp.Write("a.md", Encoding.UTF8.GetBytes("Привет"));

        var (text, hasBom) = Utf8TextFile.Read(path);

        await Assert.That(text).IsEqualTo("Привет");
        await Assert.That(hasBom).IsFalse();
    }

    [Test]
    public async Task Read_Utf8WithBom_StripsBomAndReportsIt()
    {
        using var temp = new TempDirectory();
        var path = temp.Write("a.md", WithBom("Привет"));

        var (text, hasBom) = Utf8TextFile.Read(path);

        await Assert.That(text).IsEqualTo("Привет");
        await Assert.That(hasBom).IsTrue();
    }

    [Test]
    public async Task Read_Cp1251_Throws()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var temp = new TempDirectory();
        var path = temp.Write("a.md", Encoding.GetEncoding(1251).GetBytes("Привет"));

        var thrown = false;
        try
        {
            Utf8TextFile.Read(path);
        }
        catch (TextEncodingException)
        {
            thrown = true;
        }

        await Assert.That(thrown).IsTrue();
    }

    [Test]
    public async Task Read_Utf16_Throws()
    {
        using var temp = new TempDirectory();
        var bytes = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("Привет")).ToArray();
        var path = temp.Write("a.md", bytes);

        var thrown = false;
        try
        {
            Utf8TextFile.Read(path);
        }
        catch (TextEncodingException)
        {
            thrown = true;
        }

        await Assert.That(thrown).IsTrue();
    }

    [Test]
    public async Task Write_KeepsBomFlag()
    {
        using var temp = new TempDirectory();
        var path = temp.Write("a.md", WithBom("старое"));

        var (text, hasBom) = Utf8TextFile.Read(path);
        Utf8TextFile.Write(path, text + "-новое", hasBom);

        var bytes = File.ReadAllBytes(path);
        await Assert.That(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF).IsTrue();
        await Assert.That(File.ReadAllText(path, Encoding.UTF8)).IsEqualTo("старое-новое");
    }
}
