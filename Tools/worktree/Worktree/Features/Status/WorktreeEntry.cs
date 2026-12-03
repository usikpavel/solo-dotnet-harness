namespace Worktree.Features.Status;

/// <summary>Живой инстанс Serena: прокси отдаёт его в `status --json`.</summary>
public sealed record SerenaInstance(int Port, int Pid, int MemoryMb, bool Listens, string Root);

/// <summary>Одно рабочее дерево в отчёте `status`.</summary>
public sealed record WorktreeEntry(
    string Path,
    string? Branch,
    string Head,
    bool IsDefault,
    bool IsForeign,
    bool Detached,
    bool Locked,
    bool Missing,
    int? Ahead,
    int? Behind,
    int Changes,
    IReadOnlyList<string> ChangeFiles,
    string? LastCommitDate,
    string? LastCommitSubject,
    int? IssueNumber,
    long TempFiles,
    long TempBytes,
    SerenaInstance? Serena,
    WorktreeState State);

/// <summary>Отчёт `status <NNN>`: дерево одной задачи и наличие в нём файла задачи.</summary>
public sealed record TaskStatusReport(
    string Issue,
    WorktreeEntry Worktree,
    string? IssueFile,
    string? IssueFileInDefaultTree,
    string? Hint);

/// <summary>Отчёт `status`: деревья, инстансы Serena (включая осиротевшие) и предупреждения.</summary>
public sealed record WorktreeStatusReport(
    string RepoRoot,
    string BaseBranch,
    string WorktreesRoot,
    string DefaultPath,
    IReadOnlyList<WorktreeEntry> Worktrees,
    IReadOnlyList<SerenaInstance> SerenaInstances,
    IReadOnlyList<SerenaInstance> OrphanSerena,
    bool SerenaAvailable,
    string? SerenaError,
    IReadOnlyList<string> Warnings);
