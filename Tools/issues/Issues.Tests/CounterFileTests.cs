using System.Text;
using Issues.Features.Counter;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

[NotInParallel]
public sealed class CounterFileTests
{
    [Test]
    public async Task Read_Uses_Last_Number_Line()
    {
        var path = TempFile("# Счётчик\n\nПоследний номер — ниже.\n\n7\n32\n");
        try
        {
            await Assert.That(new CounterFile(path).Read()).IsEqualTo(32);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task Read_Throws_When_No_Number()
    {
        var path = TempFile("# нет числа\n");
        try
        {
            await Assert.That(() => new CounterFile(path).Read()).Throws<InvalidDataException>();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task ReadOrZero_Tolerates_Missing_File()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".md");
        await Assert.That(new CounterFile(path).ReadOrZero()).IsEqualTo(0);
    }

    [Test]
    public async Task Write_Preserves_Bom_And_Crlf()
    {
        var path = TempFile("\uFEFF# Счётчик\r\n\r\n7\r\n", withBom: true);
        try
        {
            var counter = new CounterFile(path);
            counter.Write(8);

            var bytes = File.ReadAllBytes(path);
            await Assert.That(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF).IsTrue();
            await Assert.That(File.ReadAllText(path)).Contains("\r\n8\r\n");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task Write_Preserves_Lf_Without_Bom()
    {
        var path = TempFile("# Счётчик\n\n7\n");
        try
        {
            var counter = new CounterFile(path);
            counter.Write(8);

            var bytes = File.ReadAllBytes(path);
            await Assert.That(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF).IsFalse();
            await Assert.That(File.ReadAllText(path)).Contains("\n8\n");
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string TempFile(string content, bool withBom = false)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".md");
        File.WriteAllText(path, content, new UTF8Encoding(withBom));
        return path;
    }
}
