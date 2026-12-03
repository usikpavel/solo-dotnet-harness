using System.Text;

namespace Issues.Common;

/// <summary>Коммит явных путей: сообщение через файл, чтобы кириллица не зависела от консоли.</summary>
public static class GitCommit
{
    public static void Paths(string treePath, string message, params string[] paths)
    {
        var messagePath = Path.Combine(Path.GetTempPath(), $"issues-commit-{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllText(messagePath, message, new UTF8Encoding(false));
            var arguments = new List<string> { "commit", "-q", "-F", messagePath, "--" };
            arguments.AddRange(paths);
            GitCommand.Run(treePath, arguments.ToArray());
        }
        finally
        {
            try
            {
                File.Delete(messagePath);
            }
            catch (IOException)
            {
                // Временный файл сообщения: не удалился — не повод валить операцию.
            }
        }
    }
}
