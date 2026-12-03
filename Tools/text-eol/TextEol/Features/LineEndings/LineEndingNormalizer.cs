namespace TextEol.Features.LineEndings;

/// <summary>Приводит переводы строк одного файла к целевому виду; бинарные файлы пропускает.</summary>
public sealed class LineEndingNormalizer
{
    const int BinaryProbeLength = 8000;

    /// <summary>Двоичные расширения: `.raw` — байты страниц-фикстур без `0x00`, проба их не ловит.</summary>
    static readonly HashSet<string> BinaryExtensions = new(StringComparer.OrdinalIgnoreCase) { ".raw" };

    public NormalizationResult Normalize(string path, LineEndingKind target, bool write = true)
    {
        if (IsBinaryFile(path))
            return new NormalizationResult(path, NormalizationStatus.SkippedBinary);

        var bytes = File.ReadAllBytes(path);

        var converted = LineEndingConverter.Convert(bytes, target);

        // Каждое исправление меняет длину ровно на число правок, поэтому равная длина = файл уже в нужном виде.
        if (converted.Length == bytes.Length)
            return new NormalizationResult(path, NormalizationStatus.AlreadyNormalized);

        if (write)
            File.WriteAllBytes(path, converted);

        return new NormalizationResult(path, NormalizationStatus.Converted);
    }

    /// <summary>Проба бинарности по первым <see cref="BinaryProbeLength"/> байтам: файл дальше не читается.</summary>
    internal static bool IsBinaryFile(string path)
    {
        if (BinaryExtensions.Contains(Path.GetExtension(path)))
            return true;

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return IsBinaryStream(stream);
    }

    /// <summary>
    /// Проба бинарности по потоку. Поток вправе вернуть меньше запрошенного, поэтому дочитываем
    /// до <see cref="BinaryProbeLength"/> или конца файла.
    /// </summary>
    internal static bool IsBinaryStream(Stream stream)
    {
        Span<byte> probe = stackalloc byte[BinaryProbeLength];
        var read = 0;
        while (read < probe.Length)
        {
            var next = stream.Read(probe[read..]);
            if (next == 0)
                break;
            read += next;
        }

        return IsBinary(probe[..read]);
    }

    static bool IsBinary(ReadOnlySpan<byte> bytes)
    {
        var limit = Math.Min(bytes.Length, BinaryProbeLength);
        for (var i = 0; i < limit; i++)
        {
            if (bytes[i] == 0)
                return true;
        }

        return false;
    }
}
