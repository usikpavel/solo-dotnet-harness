namespace DotnetBuild.Features.Tests;

/// <summary>
/// Выражение VSTest из списка подстрок: каждое слагаемое ищется в полном имени теста, кроме тех, где уже
/// есть оператор VSTest (`TestCategory=Unit`). Слагаемые соединяются `|`, исключения — через `&`.
/// </summary>
public static class TestFilterExpression
{
    public static string Build(string? filter, string? exclude)
    {
        var expression = string.Join('|', Terms(filter).Select(term => HasOperator(term) ? term : "FullyQualifiedName~" + term));
        var skip = string.Join('&', Terms(exclude).Select(term => "FullyQualifiedName!~" + term));

        if (expression.Length == 0)
            return skip;
        if (skip.Length == 0)
            return expression;

        return $"({expression})&{skip}";
    }

    static IEnumerable<string> Terms(string? value) =>
        (value ?? string.Empty).Split(',').Select(term => term.Trim()).Where(term => term.Length > 0);

    static bool HasOperator(string term) => term.Any(symbol => "~=!&|()".Contains(symbol));
}
