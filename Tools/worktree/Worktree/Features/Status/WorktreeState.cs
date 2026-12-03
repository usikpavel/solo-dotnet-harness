namespace Worktree.Features.Status;

/// <summary>Состояние рабочего дерева: от него зависит, можно ли его снимать.</summary>
public enum WorktreeState
{
    Default,
    CanClose,
    MergedDirty,
    InWork,
    Detached,
    Missing,
    Locked,
    Foreign,
}

/// <summary>
/// Классификация дерева. Порядок важен: основное дерево не закрываем никогда, чужие деревья
/// (вне настроенного корня) только показываем, отсутствующий каталог — кандидат на `prune`.
/// </summary>
public static class WorktreeStateClassifier
{
    public static WorktreeState Classify(
        bool isDefault,
        bool isForeign,
        bool missing,
        bool detached,
        bool locked,
        int? ahead,
        int changes)
    {
        if (isDefault) return WorktreeState.Default;
        if (isForeign) return WorktreeState.Foreign;
        if (missing) return WorktreeState.Missing;
        if (detached) return WorktreeState.Detached;
        if (locked) return WorktreeState.Locked;
        if (ahead is > 0) return WorktreeState.InWork;
        if (changes > 0) return WorktreeState.MergedDirty;
        return WorktreeState.CanClose;
    }

    public static string ToText(WorktreeState state) => state switch
    {
        WorktreeState.Default => "default",
        WorktreeState.CanClose => "can-close",
        WorktreeState.MergedDirty => "merged-dirty",
        WorktreeState.InWork => "in-work",
        WorktreeState.Detached => "detached",
        WorktreeState.Missing => "missing",
        WorktreeState.Locked => "locked",
        WorktreeState.Foreign => "foreign",
        _ => state.ToString(),
    };
}
