namespace Issues.Features.Counter;

/// <summary>
/// Команды counter get / reserve / set / sync. Вывод — ASCII-ключи, как у прежнего скрипта.
/// Все они работают с одним файлом — `Issues/COUNTER.md` основного дерева, — поэтому из любого worktree
/// показывают и меняют одно и то же. `reserve` — единственный способ получить номер новой задачи.
/// </summary>
public static class CounterCommands
{
    public static int Get(string repoRoot)
    {
        var state = CounterReserver.State(repoRoot);
        Console.WriteLine($"counter: {state.Counter}");
        Console.WriteLine($"next: {state.Next}");
        return 0;
    }

    public static int Reserve(string repoRoot)
    {
        var change = CounterReserver.Reserve(repoRoot);
        Console.WriteLine($"reserved: {change.Number}");
        Console.WriteLine($"tree: {change.Tree} ({change.Branch})");
        Console.WriteLine($"commit: {change.Commit}");
        return 0;
    }

    public static int Set(string repoRoot, int value)
    {
        var change = CounterReserver.Set(repoRoot, value);
        Console.WriteLine($"counter: {change.Previous} -> {change.Number}");
        Console.WriteLine(change.Commit is null ? "commit: none (value unchanged)" : $"commit: {change.Commit}");
        if (change.Number < change.Previous)
        {
            Console.WriteLine("warning: counter decreased (numbers of closed tasks are not reused)");
        }

        return 0;
    }

    public static int Sync(string repoRoot)
    {
        var change = CounterReserver.Sync(repoRoot);
        Console.WriteLine($"counter: {change.Number}");
        Console.WriteLine(change.Commit is null
            ? "commit: none (counter is up to date)"
            : $"commit: {change.Commit}");
        return 0;
    }
}
