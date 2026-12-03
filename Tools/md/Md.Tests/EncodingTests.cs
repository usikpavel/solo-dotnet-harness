using System.Text;
using Md.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Tools.Common.Text;
using TUnit.Assertions;
using TUnit.Core;

namespace Md.Tests;

/// <summary>`links fix` не портит файлы: BOM сохраняется, файл не в UTF-8 — ошибка, а не запись «мусора».</summary>
public sealed class EncodingTests
{
    const string Source = "см. `Docs/A%20B.md`\n";

    [Test]
    public async Task Fix_KeepsBom()
    {
        using var temp = new TempDirectory();
        var path = System.IO.Path.Combine(temp.Path, "a.md");
        File.WriteAllText(path, Source, new UTF8Encoding(true));

        var code = new MarkdownTools(NullLogger<MarkdownTools>.Instance).Fix(temp.Path, includeArchive: false);

        var bytes = File.ReadAllBytes(path);
        await Assert.That(code).IsEqualTo(0);
        await Assert.That(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF).IsTrue();
        await Assert.That(File.ReadAllText(path, Encoding.UTF8)).IsEqualTo("см. `Docs/A B.md`\n");
    }

    [Test]
    public async Task Fix_NonUtf8_ThrowsAndLeavesFileAsIs()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var temp = new TempDirectory();
        var path = System.IO.Path.Combine(temp.Path, "a.md");
        var original = Encoding.GetEncoding(1251).GetBytes(Source);
        File.WriteAllBytes(path, original);

        var thrown = false;
        try
        {
            new MarkdownTools(NullLogger<MarkdownTools>.Instance).Fix(temp.Path, includeArchive: false);
        }
        catch (TextEncodingException)
        {
            thrown = true;
        }

        await Assert.That(thrown).IsTrue();
        await Assert.That(File.ReadAllBytes(path).SequenceEqual(original)).IsTrue();
    }
}
