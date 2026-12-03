namespace Issues.Features.Index;

/// <summary>Рабочее дерево: путь, ветка, признак основного дерева и правки файлов задач.</summary>
public sealed record IndexTree(
    string Id,
    string Path,
    string Branch,
    bool IsDefault,
    IReadOnlyList<string> DirtyIssueFiles);

/// <summary>Файл задачи в конкретном дереве: очередь, путь, содержимое и признаки.</summary>
public sealed record IndexOccurrence(
    string TreeId,
    string Queue,
    string Category,
    string RelativePath,
    string FullPath,
    string Hash,
    long Size,
    DateTime ModifiedAt,
    bool IsDirty);

/// <summary>Файл в каталоге задачи, не являющийся файлом задачи (примеры, выкладки).</summary>
public sealed record IndexMaterial(
    string TreeId,
    string Queue,
    string RelativePath,
    string FullPath,
    string Hash,
    long Size,
    DateTime ModifiedAt);

/// <summary>Задача, собранная из вхождений во всех деревьях; подзадачи — отдельные записи с ParentId.</summary>
public sealed record IndexIssue(
    string Id,
    string? ParentId,
    string Title,
    string Category,
    IReadOnlyList<IndexOccurrence> Occurrences,
    IReadOnlyList<IndexMaterial> Materials);

/// <summary>Предупреждение индекса: расхождение, которое человек решает сам.</summary>
public sealed record IndexWarning(string Kind, string Message, string? Issue, string? Tree, string? Path);

/// <summary>Единое представление задач для UI и MCP: все деревья, вхождения, материалы, предупреждения.</summary>
public sealed record IssueIndex(
    IReadOnlyList<IndexTree> Trees,
    IReadOnlyList<IndexIssue> Issues,
    int Counter,
    int MaxNumber,
    string Project,
    string RepoPath,
    IReadOnlyList<IndexWarning> Warnings);
