using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Issues.Features.Index;

namespace Issues.Features.Ui;

/// <summary>
/// Кэш индекса для UI: JSON и `ETag` пересобираются, только когда изменились деревья или файлы задач.
/// Ключ — список деревьев, правки файлов задач и размеры/время изменения всех `Issues/**/*.md`:
/// полный скан с хешами делается лишь при изменении ключа.
/// </summary>
public sealed class UiIndexCache
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    readonly object gate = new();
    string? key;
    byte[] payload = [];
    string etag = "\"\"";

    public (byte[] Payload, string ETag) Get(string repoRoot)
    {
        lock (gate)
        {
            var current = Key(repoRoot);
            if (!string.Equals(current, key, StringComparison.Ordinal))
            {
                var index = IssueIndexBuilder.Build(repoRoot);
                payload = JsonSerializer.SerializeToUtf8Bytes(index, Json);
                etag = '"' + Convert.ToHexString(SHA256.HashData(payload)) + '"';
                key = current;
            }

            return (payload, etag);
        }
    }

    static string Key(string repoRoot)
    {
        var text = new StringBuilder();
        foreach (var tree in WorktreeReader.Read(repoRoot))
        {
            text.Append(tree.Id).Append('|').Append(tree.Path).Append('|').Append(tree.Branch).Append('\n');
            foreach (var dirty in tree.DirtyIssueFiles)
            {
                text.Append("d:").Append(dirty).Append('\n');
            }

            var issuesDir = Path.Combine(tree.Path, "Issues");
            if (!Directory.Exists(issuesDir))
            {
                continue;
            }

            var files = Directory.EnumerateFiles(issuesDir, "*.md", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.Ordinal);
            foreach (var file in files)
            {
                var info = new FileInfo(file);
                text.Append(file).Append('|').Append(info.Length).Append('|')
                    .Append(info.LastWriteTimeUtc.Ticks).Append('\n');
            }
        }

        return text.ToString();
    }
}
