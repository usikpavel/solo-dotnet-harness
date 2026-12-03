using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using PsUtf8Bom.Features.Conversion;
using PsUtf8Bom.Features.Conversion.Cli;
using TUnit.Assertions;
using TUnit.Core;

namespace PsUtf8Bom.Tests;

[NotInParallel]
public sealed class BomConverterTests
{
    const string Text = "# Привет, мир\n";

    static readonly BomConverter Converter = new();

    [Test]
    public async Task Converts_Utf8_Without_Bom()
    {
        var directory = TempDirectory();
        try
        {
            var path = Write(directory, "a.ps1", Text, new UTF8Encoding(false));
            var result = Converter.Convert(path, check: false);

            await Assert.That(result.Status).IsEqualTo(ConversionStatus.Converted);
            await Assert.That(result.Detected).IsEqualTo((EncodingKind?)EncodingKind.Utf8);
            await Assert.That(HasBom(path)).IsTrue();
            await Assert.That(File.ReadAllText(path)).IsEqualTo(Text);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Skips_Utf8_With_Bom()
    {
        var directory = TempDirectory();
        try
        {
            var path = Write(directory, "a.ps1", Text, new UTF8Encoding(true));
            var before = File.ReadAllBytes(path);

            var result = Converter.Convert(path, check: false);

            await Assert.That(result.Status).IsEqualTo(ConversionStatus.AlreadyUtf8Bom);
            await Assert.That(File.ReadAllBytes(path).SequenceEqual(before)).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Converts_Cp1251_Without_Loss()
    {
        var directory = TempDirectory();
        try
        {
            var path = Path.Combine(directory, "a.ps1");
            // "# Привет" в CP1251: байты кириллицы — CF F0 E8 E2 E5 F2.
            File.WriteAllBytes(path, [0x23, 0x20, 0xCF, 0xF0, 0xE8, 0xE2, 0xE5, 0xF2]);

            var result = Converter.Convert(path, check: false);

            await Assert.That(result.Detected).IsEqualTo((EncodingKind?)EncodingKind.Cp1251);
            await Assert.That(HasBom(path)).IsTrue();
            await Assert.That(File.ReadAllText(path)).IsEqualTo("# Привет");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Converts_Utf16_Le()
    {
        var directory = TempDirectory();
        try
        {
            var path = Write(directory, "a.ps1", Text, new UnicodeEncoding(false, true));

            var result = Converter.Convert(path, check: false);

            await Assert.That(result.Detected).IsEqualTo((EncodingKind?)EncodingKind.Utf16Le);
            await Assert.That(HasBom(path)).IsTrue();
            await Assert.That(File.ReadAllText(path)).IsEqualTo(Text);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Skips_Binary()
    {
        var directory = TempDirectory();
        try
        {
            var path = Path.Combine(directory, "a.bin");
            byte[] bytes = [0x50, 0x4B, 0x03, 0x04, 0x00, 0x00, 0x14];
            File.WriteAllBytes(path, bytes);

            var result = Converter.Convert(path, check: false);

            await Assert.That(result.Status).IsEqualTo(ConversionStatus.SkippedBinary);
            await Assert.That(File.ReadAllBytes(path).SequenceEqual(bytes)).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Never_Touches_Batch_File()
    {
        var directory = TempDirectory();
        try
        {
            var path = Write(directory, "run.cmd", "@echo off\n", new UTF8Encoding(false));
            var before = File.ReadAllBytes(path);

            var result = Converter.Convert(path, check: false);

            await Assert.That(result.Status).IsEqualTo(ConversionStatus.SkippedBatch);
            await Assert.That(result.Detected).IsNull();
            await Assert.That(File.ReadAllBytes(path).SequenceEqual(before)).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Check_Does_Not_Write()
    {
        var directory = TempDirectory();
        try
        {
            var path = Write(directory, "a.ps1", Text, new UTF8Encoding(false));
            var before = File.ReadAllBytes(path);

            var result = Converter.Convert(path, check: true);

            await Assert.That(result.Status).IsEqualTo(ConversionStatus.WouldConvert);
            await Assert.That(File.ReadAllBytes(path).SequenceEqual(before)).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Collect_By_Filter_And_Recurse()
    {
        var directory = TempDirectory();
        try
        {
            Write(directory, "a.ps1", "", new UTF8Encoding(false));
            Write(directory, "b.ps1", "", new UTF8Encoding(false));
            Write(directory, "c.txt", "", new UTF8Encoding(false));
            var sub = Directory.CreateDirectory(Path.Combine(directory, "sub"));
            Write(sub.FullName, "d.ps1", "", new UTF8Encoding(false));

            await Assert.That(FileTargets.Collect(directory, "*.ps1", recurse: false).Count).IsEqualTo(2);
            await Assert.That(FileTargets.Collect(directory, "*.ps1", recurse: true).Count).IsEqualTo(3);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Check_Command_Returns_1_When_Conversion_Needed()
    {
        var directory = TempDirectory();
        try
        {
            Write(directory, "a.ps1", Text, new UTF8Encoding(false));

            var code = ConvertCommand.Run(
                new ConversionRequest(directory, "*.ps1", Recurse: false, Check: true),
                Converter,
                NullLogger.Instance);

            await Assert.That(code).IsEqualTo(1);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Check_Command_Returns_0_On_Clean_Directory()
    {
        var directory = TempDirectory();
        try
        {
            Write(directory, "a.ps1", Text, new UTF8Encoding(true));

            var code = ConvertCommand.Run(
                new ConversionRequest(directory, "*.ps1", Recurse: false, Check: true),
                Converter,
                NullLogger.Instance);

            await Assert.That(code).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    static string TempDirectory() => Directory.CreateTempSubdirectory("ps-utf8-bom-").FullName;

    static string Write(string directory, string name, string content, Encoding encoding)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, content, encoding);
        return path;
    }

    static bool HasBom(string path)
    {
        var bytes = File.ReadAllBytes(path);
        return bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
    }
}
