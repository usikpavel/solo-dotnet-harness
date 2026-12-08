using System.Diagnostics;

namespace HarnessUpdate.Features.Update;

/// <summary>Проверяет, что в проекте нет незакоммиченных правок, кроме собственного состояния.</summary>
public static class GitGuard
{
    public static IReadOnlyList<string> DirtyPaths(string projectRoot)
    {
        try
        {
            var info = new ProcessStartInfo("git")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            info.ArgumentList.Add("-C");
            info.ArgumentList.Add(projectRoot);
            info.ArgumentList.Add("status");
            info.ArgumentList.Add("--porcelain");

            using var process = Process.Start(info);
            if (process is null)
                return ["git не запустился"];

            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
                return ["git status завершился с ошибкой"];

            return output
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.TrimEnd())
                .Where(line => !line.Contains(".solodotnetharness/", StringComparison.Ordinal))
                .ToArray();
        }
        catch (Exception)
        {
            return ["git не запустился"];
        }
    }
}
