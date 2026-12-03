using System.Text.Encodings.Web;
using System.Text.Json;

namespace Issues.Features.Index;

public static class IndexCommands
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static int Print(string repoRoot, bool json)
    {
        var index = IssueIndexBuilder.Build(repoRoot);
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(index, JsonOptions));
            return 0;
        }

        var defaultTree = index.Trees.FirstOrDefault(tree => tree.IsDefault);
        Console.WriteLine($"repo: {defaultTree?.Path ?? repoRoot} ({defaultTree?.Branch ?? "?"})");
        Console.WriteLine($"trees: {index.Trees.Count}");
        foreach (var tree in index.Trees)
        {
            var mark = tree.IsDefault ? "default" : "      ";
            Console.WriteLine($"  {mark} {tree.Id,-28} {tree.Branch,-40} правок: {tree.DirtyIssueFiles.Count,-3} {tree.Path}");
        }

        var subtasks = index.Issues.Count(issue => issue.ParentId is not null);
        Console.WriteLine($"issues: {index.Issues.Count} (подзадач: {subtasks})");
        Console.WriteLine($"counter: {index.Counter}, max: {index.MaxNumber}");
        Console.WriteLine($"warnings: {index.Warnings.Count}");
        foreach (var warning in index.Warnings)
        {
            var issue = warning.Issue is null ? string.Empty : $" (задача {warning.Issue})";
            var tree = warning.Tree is null ? string.Empty : $" [{warning.Tree}]";
            Console.WriteLine($"  {warning.Kind}{issue}{tree}: {warning.Message}");
        }

        return 0;
    }
}
