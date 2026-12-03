using System.Globalization;
using System.Text;

namespace Issues.Features.Counter;

/// <summary>
/// Файл Issues/COUNTER.md: последняя строка, состоящая только из цифр, — последний использованный
/// номер задачи. При записи сохраняем BOM и стиль переводов строк исходного файла.
/// </summary>
public sealed class CounterFile(string path)
{
    public string Path { get; } = path;

    public int Read()
    {
        if (!File.Exists(Path))
        {
            throw new FileNotFoundException("counter file not found", Path);
        }

        int? value = null;
        foreach (var line in File.ReadAllLines(Path))
        {
            if (TryParseNumber(line, out var number))
            {
                value = number;
            }
        }

        return value ?? throw new InvalidDataException($"no number line in counter file: {Path}");
    }

    /// <summary>Чтение для отчёта: отсутствующий файл — это ноль, а не сбой.</summary>
    public int ReadOrZero() => File.Exists(Path) ? Read() : 0;

    public void Write(int value)
    {
        var lines = File.ReadAllLines(Path);
        var index = -1;
        for (var i = 0; i < lines.Length; i++)
        {
            if (TryParseNumber(lines[i], out _))
            {
                index = i;
            }
        }

        if (index < 0)
        {
            throw new InvalidDataException($"no number line in counter file: {Path}");
        }

        var text = File.ReadAllText(Path);
        var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var bytes = File.ReadAllBytes(Path);
        var hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;

        lines[index] = value.ToString(CultureInfo.InvariantCulture);
        File.WriteAllText(Path, string.Join(newline, lines) + newline, new UTF8Encoding(hasBom));
    }

    private static bool TryParseNumber(string line, out int value)
        => int.TryParse(line.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value);
}
