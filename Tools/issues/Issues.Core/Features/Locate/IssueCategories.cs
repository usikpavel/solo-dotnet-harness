using System.Text.RegularExpressions;

namespace Issues.Core.Features.Locate;

/// <summary>
/// Категория задачи из имени файла: «100. Feat - …» → Feat, «100.1. Sub.md» → Other.
/// Категория остаётся частью имени файла; неизвестная или отсутствующая не считается ошибкой.
/// </summary>
public static class IssueCategories
{
    public const string Other = "Other";

    private static readonly string[] Order =
    [
        "Bug",
        "Feat",
        "Refactor",
        "Arch",
        "Infra",
        "Research",
        "Docs",
        "Test",
        "Report",
        Other,
    ];

    private static readonly Dictionary<string, string> ByName = Order
        .ToDictionary(name => name, name => name, StringComparer.OrdinalIgnoreCase);

    private static readonly Regex FileName = new(
        @"^\d+(?:\.\d+)*\.\s*(?<rest>.+)$",
        RegexOptions.Compiled);

    private static readonly Regex CategoryPrefix = new(
        @"^(?<category>[^\-–—]+?)\s*[\-–—]\s+",
        RegexOptions.Compiled);

    /// <summary>Порядок категорий для фильтров и вывода; <see cref="Other"/> — последняя.</summary>
    public static IReadOnlyList<string> All => Order;

    /// <summary>Категория из имени файла; <see cref="Other"/> — если её нет или она неизвестна.</summary>
    public static string FromFileName(string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var file = FileName.Match(stem);
        if (!file.Success)
        {
            return Other;
        }

        var prefix = CategoryPrefix.Match(file.Groups["rest"].Value);
        return prefix.Success && TryNormalize(prefix.Groups["category"].Value, out var category)
            ? category
            : Other;
    }

    /// <summary>Приводит категорию к каноническому написанию без учёта регистра.</summary>
    public static bool TryNormalize(string value, out string category)
        => ByName.TryGetValue(value.Trim(), out category!);

    /// <summary>Каноническое имя категории; неизвестная — исключение со списком допустимых.</summary>
    public static string Normalize(string value)
        => TryNormalize(value, out var category)
            ? category
            : throw new ArgumentException(
                $"неизвестная категория «{value}»; есть: {string.Join(", ", Order)}");
}
