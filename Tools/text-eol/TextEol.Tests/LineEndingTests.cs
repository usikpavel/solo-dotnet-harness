using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using TextEol.Features.LineEndings;
using TextEol.Features.LineEndings.Cli;
using TUnit.Assertions;
using TUnit.Core;

namespace TextEol.Tests;

[NotInParallel]
public sealed class LineEndingTests
{
    [Test]
    public async Task Lf_Becomes_Crlf()
    {
        byte[] source = "a\nb\n"u8.ToArray();

        var result = LineEndingConverter.Convert(source, LineEndingKind.Crlf);

        await Assert.That(Encoding.UTF8.GetString(result)).IsEqualTo("a\r\nb\r\n");
    }

    [Test]
    public async Task Crlf_Is_Not_Doubled()
    {
        byte[] source = "a\r\nb\r\n"u8.ToArray();

        var result = LineEndingConverter.Convert(source, LineEndingKind.Crlf);

        await Assert.That(result.SequenceEqual(source)).IsTrue();
    }

    [Test]
    public async Task Mixed_Endings_Become_Crlf()
    {
        byte[] source = "a\r\nb\nc"u8.ToArray();

        var result = LineEndingConverter.Convert(source, LineEndingKind.Crlf);

        await Assert.That(Encoding.UTF8.GetString(result)).IsEqualTo("a\r\nb\r\nc");
    }

    [Test]
    public async Task Crlf_Becomes_Lf()
    {
        byte[] source = "a\r\nb\r\n"u8.ToArray();

        var result = LineEndingConverter.Convert(source, LineEndingKind.Lf);

        await Assert.That(Encoding.UTF8.GetString(result)).IsEqualTo("a\nb\n");
    }

    [Test]
    public async Task Lone_Cr_Is_Kept()
    {
        byte[] source = "a\rb\n"u8.ToArray();

        var result = LineEndingConverter.Convert(source, LineEndingKind.Lf);

        await Assert.That(result.SequenceEqual(source)).IsTrue();
    }

    [Test]
    public async Task Normalizer_Preserves_Bom_And_Text()
    {
        var directory = TempDirectory();
        try
        {
            var path = Path.Combine(directory, "a.ps1");
            var text = "# Привет\n$a = 1\n";
            File.WriteAllText(path, text, new UTF8Encoding(true));

            var result = new LineEndingNormalizer().Normalize(path, LineEndingKind.Crlf);

            await Assert.That(result.Status).IsEqualTo(NormalizationStatus.Converted);
            await Assert.That(File.ReadAllText(path)).IsEqualTo(text.Replace("\n", "\r\n"));
            var bytes = File.ReadAllBytes(path);
            await Assert.That(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Normalizer_Skips_Already_Normalized()
    {
        var directory = TempDirectory();
        try
        {
            var path = Path.Combine(directory, "a.txt");
            File.WriteAllBytes(path, "a\r\nb\r\n"u8.ToArray());
            var before = File.ReadAllBytes(path);

            var result = new LineEndingNormalizer().Normalize(path, LineEndingKind.Crlf);

            await Assert.That(result.Status).IsEqualTo(NormalizationStatus.AlreadyNormalized);
            await Assert.That(File.ReadAllBytes(path).SequenceEqual(before)).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Normalizer_Skips_Binary()
    {
        var directory = TempDirectory();
        try
        {
            var path = Path.Combine(directory, "a.bin");
            byte[] bytes = [0x50, 0x4B, 0x03, 0x04, 0x00, 0x0A];
            File.WriteAllBytes(path, bytes);

            var result = new LineEndingNormalizer().Normalize(path, LineEndingKind.Crlf);

            await Assert.That(result.Status).IsEqualTo(NormalizationStatus.SkippedBinary);
            await Assert.That(File.ReadAllBytes(path).SequenceEqual(bytes)).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Normalizer_Skips_Raw_By_Extension()
    {
        var directory = TempDirectory();
        try
        {
            var path = Path.Combine(directory, "page.raw");
            byte[] bytes = [0x41, 0x0A, 0x42];
            File.WriteAllBytes(path, bytes);

            var result = new LineEndingNormalizer().Normalize(path, LineEndingKind.Crlf);

            await Assert.That(result.Status).IsEqualTo(NormalizationStatus.SkippedBinary);
            await Assert.That(File.ReadAllBytes(path).SequenceEqual(bytes)).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Binary_Probe_Reads_Until_Marker_After_Short_Reads()
    {
        byte[] bytes = new byte[9000];
        bytes.AsSpan().Fill((byte)'a');
        bytes[5000] = 0;
        var stream = new ShortReadStream(bytes, maxRead: 100);

        var binary = LineEndingNormalizer.IsBinaryStream(stream);

        await Assert.That(binary).IsTrue();
        await Assert.That(stream.BytesRead).IsEqualTo(8000);
    }

    [Test]
    public async Task Binary_Probe_Reads_No_More_Than_Its_Length()
    {
        byte[] bytes = new byte[9000];
        bytes.AsSpan().Fill((byte)'a');
        var stream = new ShortReadStream(bytes, maxRead: 300);

        var binary = LineEndingNormalizer.IsBinaryStream(stream);

        await Assert.That(binary).IsFalse();
        await Assert.That(stream.BytesRead).IsEqualTo(8000);
    }

    [Test]
    public async Task Walker_Skips_Service_Directories()
    {
        var directory = TempDirectory();
        try
        {
            var kept = Write(directory, "a.txt");
            var nested = Directory.CreateDirectory(Path.Combine(directory, "src")).FullName;
            Write(nested, "b.txt");

            foreach (var skipped in new[]
                     {
                         "bin", "obj", ".out", ".git", "node_modules", ".vs",
                         ".venv", "venv", "__pycache__", ".mypy_cache", ".pytest_cache",
                         "checkpoints", "upstream", "Output", "Temp",
                     })
            {
                var path = Directory.CreateDirectory(Path.Combine(directory, skipped)).FullName;
                Write(path, "c.txt");
            }

            var files = FileWalker.Collect(directory);

            await Assert.That(files.Count).IsEqualTo(2);
            await Assert.That(files.Contains(kept)).IsTrue();
            await Assert.That(files.Any(file => file.Contains("node_modules"))).IsFalse();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Walker_Takes_Explicit_File_In_Skipped_Directory()
    {
        var directory = TempDirectory();
        try
        {
            var bin = Directory.CreateDirectory(Path.Combine(directory, "bin")).FullName;
            var path = Write(bin, "a.txt");

            var files = FileWalker.Collect(path);

            await Assert.That(files.Count).IsEqualTo(1);
            await Assert.That(files[0]).IsEqualTo(path);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Walker_Skips_Git_File_In_Worktree_Root()
    {
        var directory = TempDirectory();
        try
        {
            var kept = Write(directory, "a.txt");
            File.WriteAllText(Path.Combine(directory, ".git"), "gitdir: ../.git/worktrees/186\n");

            var files = FileWalker.Collect(directory);

            await Assert.That(files.Count).IsEqualTo(1);
            await Assert.That(files[0]).IsEqualTo(kept);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Walker_Skips_Explicit_Git_File()
    {
        var directory = TempDirectory();
        try
        {
            var path = Path.Combine(directory, ".git");
            File.WriteAllText(path, "gitdir: ../.git/worktrees/186\n");

            var files = FileWalker.Collect(path);

            await Assert.That(files.Count).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Command_Converts_Directory()
    {
        var directory = TempDirectory();
        try
        {
            var path = Write(directory, "a.txt");

            var code = ConvertCommand.Run(
                [directory],
                LineEndingKind.Crlf,
                list: false,
                check: false,
                new LineEndingNormalizer(),
                NullLogger.Instance);

            await Assert.That(code).IsEqualTo(0);
            await Assert.That(File.ReadAllText(path)).IsEqualTo("a\r\nb\r\n");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Command_Converts_Several_Paths()
    {
        var directory = TempDirectory();
        try
        {
            var first = Write(directory, "a.txt");
            var second = Write(directory, "b.txt");

            var code = ConvertCommand.Run(
                [first, second],
                LineEndingKind.Crlf,
                list: false,
                check: false,
                new LineEndingNormalizer(),
                NullLogger.Instance);

            await Assert.That(code).IsEqualTo(0);
            await Assert.That(File.ReadAllText(first)).IsEqualTo("a\r\nb\r\n");
            await Assert.That(File.ReadAllText(second)).IsEqualTo("a\r\nb\r\n");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Command_Converts_Nothing_When_A_Path_Has_No_Files()
    {
        var directory = TempDirectory();
        try
        {
            var file = Write(directory, "a.txt");
            var empty = Directory.CreateDirectory(Path.Combine(directory, "empty")).FullName;

            var thrown = false;
            try
            {
                ConvertCommand.Run(
                    [file, empty],
                    LineEndingKind.Crlf,
                    list: false,
                    check: false,
                    new LineEndingNormalizer(),
                    NullLogger.Instance);
            }
            catch (FileNotFoundException)
            {
                thrown = true;
            }

            await Assert.That(thrown).IsTrue();
            await Assert.That(File.ReadAllText(file)).IsEqualTo("a\nb\n");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Check_mode_Reports_Without_Writing()
    {
        var directory = TempDirectory();
        try
        {
            var path = Write(directory, "a.txt");
            var normalizer = new LineEndingNormalizer();

            var result = normalizer.Normalize(path, LineEndingKind.Crlf, write: false);

            await Assert.That(result.Status).IsEqualTo(NormalizationStatus.Converted);
            await Assert.That(File.ReadAllText(path)).IsEqualTo("a\nb\n");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    static string TempDirectory() => Directory.CreateTempSubdirectory("text-eol-").FullName;

    static string Write(string directory, string name)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllBytes(path, "a\nb\n"u8.ToArray());
        return path;
    }
}

/// <summary>Поток с управляемым коротким чтением: проверяем дочитывание пробы и её границу.</summary>
sealed class ShortReadStream(byte[] data, int maxRead) : Stream
{
    public int BytesRead { get; private set; }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => data.Length;

    public override long Position
    {
        get => BytesRead;
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var size = Math.Min(Math.Min(count, maxRead), data.Length - BytesRead);
        if (size <= 0)
            return 0;

        data.AsSpan(BytesRead, size).CopyTo(buffer.AsSpan(offset, size));
        BytesRead += size;
        return size;
    }

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
