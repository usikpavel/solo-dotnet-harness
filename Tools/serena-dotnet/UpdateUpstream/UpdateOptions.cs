namespace UpdateUpstream;

/// <summary>Параметры обновления вендоренного `upstream/` из репозитория клона.</summary>
public sealed record UpdateOptions(string Root, string Url, string? Ref, bool DryRun);

/// <summary>Ошибка обновления: сообщение показывается пользователю, код возврата — 1.</summary>
public sealed class UpdateException(string message) : Exception(message);
