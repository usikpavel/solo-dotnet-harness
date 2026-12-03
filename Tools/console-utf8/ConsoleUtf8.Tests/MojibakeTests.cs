using System.Text;
using ConsoleUtf8.Features.Capture;
using ConsoleUtf8.Features.Suspect;
using TUnit.Assertions;
using TUnit.Core;

namespace ConsoleUtf8.Tests;

public sealed class MojibakeTests
{
    [Test]
    public async Task Clean_Russian_Is_Not_Suspect()
    {
        await Assert.That(MojibakeDetector.IsSuspect("187: интерфейс объединённого dotnet-build (#187)")).IsFalse();
    }

    [Test]
    public async Task Latin_And_Punctuation_Are_Not_Suspect()
    {
        await Assert.That(MojibakeDetector.IsSuspect("run: exit=0 enc=utf8 out=D:\\a\\.out\\stdout.txt")).IsFalse();
    }

    [Test]
    public async Task Utf8_Read_As_Gbk_Is_Suspect()
    {
        // «Привет», прочитанный как GBK
        await Assert.That(MojibakeDetector.IsSuspect("\u889A\u891A\u61C8\u80C1\u68B5\u8918")).IsTrue();
    }

    [Test]
    public async Task Utf8_Read_As_Cp866_Is_Suspect()
    {
        // «Привет», прочитанный как CP866: символы рисования рамок
        await Assert.That(MojibakeDetector.IsSuspect("\u2558\u2565\u2560\u2561")).IsTrue();
    }

    [Test]
    public async Task Replacement_Char_Is_Suspect()
    {
        await Assert.That(MojibakeDetector.IsSuspect("Сообщение\uFFFD сбито")).IsTrue();
    }

    [Test]
    public async Task Writer_Strips_Bom_And_Writes_Without_Bom()
    {
        var path = Path.Combine(Path.GetTempPath(), "console-utf8-" + Path.GetRandomFileName() + ".txt");
        try
        {
            var bytes = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("Привет")).ToArray();

            OutputWriter.Write(path, bytes, "utf16");

            var written = File.ReadAllBytes(path);
            await Assert.That(written.SequenceEqual(Encoding.UTF8.GetBytes("Привет"))).IsTrue();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task Cjk_Profile_Allows_Cjk_Text()
    {
        var profile = SuspectProfile.Parse(CjkProfile);

        await Assert.That(MojibakeDetector.IsSuspect("你好，世界。日本語のテキスト。한국어 텍스트", profile)).IsFalse();
    }

    [Test]
    public async Task Cjk_Profile_Flags_Cp866_Decoded_Cjk()
    {
        var profile = SuspectProfile.Parse(CjkProfile);
        var mojibake = Encodings.ByName("cp866").GetString(Encoding.UTF8.GetBytes("你好世界"));

        await Assert.That(MojibakeDetector.IsSuspect(mojibake, profile)).IsTrue();
    }

    [Test]
    public async Task Cyrillic_Profile_Flags_Gbk_Decoded_Cyrillic()
    {
        var mojibake = Encodings.ByName("cp936").GetString(Encoding.UTF8.GetBytes("Привет"));

        await Assert.That(MojibakeDetector.IsSuspect(mojibake)).IsTrue();
    }

    [Test]
    public async Task Profile_Load_Missing_File_Returns_Default()
    {
        var path = Path.Combine(Path.GetTempPath(), "console-utf8-profile-" + Path.GetRandomFileName() + ".json");

        var profile = SuspectProfile.Load(path);

        await Assert.That(profile.Name).IsEqualTo("cyrillic");
    }

    [Test]
    public async Task Profile_Parse_Rejects_Bad_Range()
    {
        var thrown = false;
        try
        {
            SuspectProfile.Parse("""{ "name": "bad", "ranges": ["4E00-9FFF"] }""");
        }
        catch (InvalidOperationException)
        {
            thrown = true;
        }

        await Assert.That(thrown).IsTrue();
    }

    const string CjkProfile = """
        {
          "name": "cjk",
          "encoding": "utf8",
          "ranges": ["U+3000-U+303F", "U+3040-U+30FF", "U+3400-U+4DBF", "U+4E00-U+9FFF", "U+AC00-U+D7AF", "U+F900-U+FAFF", "U+FF00-U+FFEF"]
        }
        """;
}
