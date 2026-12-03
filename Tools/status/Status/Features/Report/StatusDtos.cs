namespace Status.Features.Report;

/// <summary>Задача в отчёте `issues status --json`.</summary>
public sealed record IssueGroupDto(
    int Number,
    int Commits,
    string Last,
    bool HasBranch,
    bool Merged,
    bool Ready,
    IReadOnlyList<string> Files);

/// <summary>Очереди Issues и счётчик — как их отдаёт `Tools\issues status --json`.</summary>
public sealed record IssuesStatusDto(
    string BaseBranch,
    string CurrentBranch,
    int Counter,
    int MaxIssue,
    bool CounterStale,
    IReadOnlyList<IssueGroupDto> InProgress,
    IReadOnlyList<IssueGroupDto> Review);

/// <summary>Живой инстанс Serena в отчёте `worktree status --json`.</summary>
public sealed record SerenaDto(int Port, int Pid, int MemoryMb, bool Listens, string Root);

/// <summary>Запущенный прокси Serena: pid, транспорт, порт и корень по умолчанию.</summary>
public sealed record ProxyDto(int Pid, string Transport, int Port, string? Root, string? Exe);

/// <summary>Рабочее дерево в отчёте `worktree status --json`.</summary>
public sealed record WorktreeDto(
    string Path,
    string? Branch,
    bool IsDefault,
    int? Ahead,
    int? Behind,
    int Changes,
    long TempFiles,
    long TempBytes,
    int? IssueNumber,
    SerenaDto? Serena,
    string State);

/// <summary>Деревья и Serena — как их отдаёт `Tools\worktree status --json`.</summary>
public sealed record WorktreeStatusDto(
    string RepoRoot,
    string BaseBranch,
    string WorktreesRoot,
    string DefaultPath,
    IReadOnlyList<WorktreeDto> Worktrees,
    IReadOnlyList<SerenaDto> SerenaInstances,
    IReadOnlyList<SerenaDto> OrphanSerena,
    bool SerenaAvailable,
    string? SerenaError,
    IReadOnlyList<string> Warnings);

/// <summary>Вхождение задачи — как его отдаёт `issues find <NNN> --json`.</summary>
public sealed record IssueFoundDto(
    string Id,
    int Number,
    string TreeId,
    string Queue,
    string Category,
    string Name,
    string RelativePath,
    string Path);

/// <summary>Копия файла задачи в одном из рабочих деревьев.</summary>
public sealed record TaskCopyDto(string TreeId, string Queue, string Path);

/// <summary>Сводка по одной задаче: где лежит, в каком дереве, влито ли и что дальше.</summary>
public sealed record TaskStatusDto(
    string Number,
    string Queue,
    string Path,
    string? Tree,
    string? Branch,
    int? Ahead,
    int? Behind,
    bool Merged,
    bool Ready,
    IReadOnlyList<TaskCopyDto> Copies,
    string Next);

/// <summary>Сводный отчёт `status`: очереди, деревья, прокси, Serena и предупреждения.</summary>
public sealed record StatusReport(
    string RepoRoot,
    string BaseBranch,
    string CurrentBranch,
    IssuesStatusDto Issues,
    WorktreeStatusDto Worktrees,
    IReadOnlyList<ProxyDto> Proxies,
    IReadOnlyList<string> Warnings);
