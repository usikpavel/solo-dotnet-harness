using System.Text.Json;

namespace Issues.Features.Status;

/// <summary>Задача в машинном отчёте status.</summary>
public sealed record StatusGroupDto(
    int Number,
    int Commits,
    string Last,
    bool HasBranch,
    bool Merged,
    bool Ready,
    IReadOnlyList<string> Files);

/// <summary>Машинный отчёт status: очереди, коммиты, счётчик. Потребители — Tools/status и MCP.</summary>
public sealed record StatusDto(
    string BaseBranch,
    string CurrentBranch,
    int Counter,
    int MaxIssue,
    bool CounterStale,
    IReadOnlyList<StatusGroupDto> InProgress,
    IReadOnlyList<StatusGroupDto> Review)
{
    public static StatusDto From(
        string baseBranch,
        string currentBranch,
        IReadOnlyList<IssueGroup> inProgress,
        IReadOnlyList<IssueGroup> review,
        int counter,
        int maxIssue)
        => new(
            baseBranch,
            currentBranch,
            counter,
            maxIssue,
            counter < maxIssue,
            inProgress.Select(ToDto).ToArray(),
            review.Select(ToDto).ToArray());

    static StatusGroupDto ToDto(IssueGroup group)
        => new(
            group.Number,
            group.Commits,
            group.Last,
            group.HasBranch,
            group.Merged,
            group.Files.Any(file => file.ReadyForReview),
            group.Files.Select(file => file.RelativePath).ToArray());
}

/// <summary>Сериализация отчёта status.</summary>
public static class StatusJson
{
    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Serialize(StatusDto status) => JsonSerializer.Serialize(status, Options);
}
