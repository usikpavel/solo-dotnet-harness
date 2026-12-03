namespace Issues.Common;

/// <summary>Отказ команды с кодом возврата: 2 — не найдено, 4 — не совпал хеш, 1 — прочее.</summary>
public class IssueCommandException(string message, int code = 1) : Exception(message)
{
    public int Code { get; } = code;
}
