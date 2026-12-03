namespace Issues.Features.Move;

/// <summary>Команда move: один файл одного дерева, вывод — ASCII-ключи, коды возврата как у find/show.</summary>
public static class MoveCommands
{
    public static int Run(
        string repoRoot,
        string number,
        string? tree,
        string? to,
        string? expectedHash,
        bool noCommit,
        bool force)
    {
        if (tree is not { Length: > 0 } || to is not { Length: > 0 })
        {
            Console.Error.WriteLine("move: нужны --tree и --to; хеш — только для изменённого файла");
            return 1;
        }

        try
        {
            var result = IssueMover.Move(repoRoot, new MoveRequest(number, tree, to, expectedHash, !noCommit, force));
            Console.WriteLine($"moved: {result.Number}");
            Console.WriteLine($"tree: {result.Tree}");
            Console.WriteLine($"from: {result.From}");
            Console.WriteLine($"to: {result.To}");
            Console.WriteLine(result.Commit is null ? "commit: none (staged)" : $"commit: {result.Commit}");
            return 0;
        }
        catch (IssueMoveException ex)
        {
            Console.Error.WriteLine($"move: {ex.Message}");
            foreach (var variant in ex.Variants)
            {
                Console.Error.WriteLine($"  {variant.TreeId}/{variant.Queue}: Issues/{variant.Path}");
            }

            return ex.Code;
        }
    }
}
