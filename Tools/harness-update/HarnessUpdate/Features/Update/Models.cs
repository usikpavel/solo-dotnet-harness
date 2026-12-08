namespace HarnessUpdate.Features.Update;

/// <summary>Вид компонента харнесса.</summary>
public enum ComponentKind
{
    Tool,
    Skill,
    Rule,
}

/// <summary>Компонент: инструмент, скилл или правило и его пути от корня проекта.</summary>
public sealed record Component(ComponentKind Kind, string Name, IReadOnlyList<string> RelativePaths);

/// <summary>Что сделать с файлом.</summary>
public enum ChangeKind
{
    Add,
    Update,
    Delete,
}

/// <summary>Одно изменение файла в проекте.</summary>
public sealed record FileChange(string RelativePath, ChangeKind Kind);

/// <summary>План одного компонента.</summary>
public sealed record ComponentPlan(Component Component, IReadOnlyList<FileChange> Changes);

/// <summary>План обновления: компоненты, исключения и разовые удаления.</summary>
public sealed record UpdatePlan(
    IReadOnlyList<ComponentPlan> Components,
    IReadOnlyList<string> Excluded,
    IReadOnlyList<string> MigrationRemovals)
{
    public int AddCount => Count(ChangeKind.Add);

    public int UpdateCount => Count(ChangeKind.Update);

    public int DeleteCount => Count(ChangeKind.Delete);

    public bool IsEmpty => Components.All(plan => plan.Changes.Count == 0) && MigrationRemovals.Count == 0;

    int Count(ChangeKind kind) => Components.Sum(plan => plan.Changes.Count(change => change.Kind == kind));
}
