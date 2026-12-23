using Tools.Common.Commands;

namespace Crosslinks.Features.Check;

/// <summary>Последний тег репозитория зависимости: только теги, влитые в main, порядок — по дате создания.</summary>
public static class GitTags
{
    public static async Task<string> LatestVersionAsync(string repositoryPath, CancellationToken cancellationToken)
    {
        var result = await CommandRunner.RunAsync(
            "git",
            ["-C", repositoryPath, "tag", "--merged", "main", "--sort=-creatordate"],
            repositoryPath,
            cancellationToken);
        if (!result.Succeeded)
            throw new InvalidOperationException($"git tag в {repositoryPath}: {Error(result)}");

        var tag = result.StandardOutput
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.Length > 0);
        if (tag is null)
            throw new InvalidOperationException($"в {repositoryPath} нет тегов, влитых в main");

        return tag.TrimStart('v', 'V');
    }

    static string Error(ToolResult result)
    {
        var text = string.IsNullOrWhiteSpace(result.StandardError) ? result.StandardOutput : result.StandardError;
        var lines = text.Trim().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return lines.Length == 0 ? $"код {result.ExitCode}" : lines[^1].Trim();
    }
}
