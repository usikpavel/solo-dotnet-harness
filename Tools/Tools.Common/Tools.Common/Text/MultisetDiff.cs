namespace Tools.Common.Text;

/// <summary>
/// Разность двух списков строк. Сравнение как **мультимножества**: если строка встречается в левом списке
/// трижды, а в правом дважды, в разницу попадает одна строка — повтор не теряется и не задваивается.
/// Нужна везде, где сверяются тексты: XML, строки файлов и документов.
/// </summary>
public static class MultisetDiff
{
    public static (IReadOnlyList<string> OnlyLeft, IReadOnlyList<string> OnlyRight) Compute(
        IReadOnlyList<string> left,
        IReadOnlyList<string> right)
    {
        var rightCounts = Count(right);
        var onlyLeft = new List<string>();

        foreach (var line in left)
        {
            if (rightCounts.TryGetValue(line, out var count) && count > 0)
            {
                rightCounts[line] = count - 1;
                continue;
            }

            onlyLeft.Add(line);
        }

        var leftCounts = Count(left);
        var onlyRight = new List<string>();

        foreach (var line in right)
        {
            if (leftCounts.TryGetValue(line, out var count) && count > 0)
            {
                leftCounts[line] = count - 1;
                continue;
            }

            onlyRight.Add(line);
        }

        return (onlyLeft, onlyRight);
    }

    static Dictionary<string, int> Count(IReadOnlyList<string> lines)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var line in lines)
            counts[line] = counts.TryGetValue(line, out var count) ? count + 1 : 1;

        return counts;
    }
}
