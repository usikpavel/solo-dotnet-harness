namespace Issues.Features.Mcp;

/// <summary>Корень репозитория для MCP-инструментов: индекс и счётчик строятся заново на каждый вызов.</summary>
public sealed class IssuesMcpContext(string repoRoot)
{
    public string RepoRoot { get; } = repoRoot;
}
