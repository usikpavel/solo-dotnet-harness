using System.Diagnostics;
using System.Text.Json;

namespace HarnessUpdate.Features.Update;

/// <summary>Применяет план: копирует, обновляет и удаляет файлы; пишет состояние.</summary>
public static class Applier
{
    public static void Apply(string sourceRoot, string sourceOrigin, string projectRoot, UpdatePlan plan, ProjectConfig config)
    {
        foreach (var componentPlan in plan.Components)
        {
            foreach (var change in componentPlan.Changes)
            {
                var source = Path.Combine(sourceRoot, Planner.ToSystem(change.RelativePath));
                var target = Path.Combine(projectRoot, Planner.ToSystem(change.RelativePath));
                switch (change.Kind)
                {
                    case ChangeKind.Add:
                    case ChangeKind.Update:
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        File.Copy(source, target, overwrite: true);
                        break;
                    case ChangeKind.Delete:
                        if (File.Exists(target))
                            File.Delete(target);
                        break;
                }
            }

            foreach (var relativeRoot in componentPlan.Component.RelativePaths)
                RemoveEmptyDirectories(Path.Combine(projectRoot, Planner.ToSystem(relativeRoot)));
        }

        foreach (var relative in plan.MigrationRemovals)
        {
            var path = Path.Combine(projectRoot, Planner.ToSystem(relative));
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
            else if (File.Exists(path))
                File.Delete(path);
        }

        WriteState(sourceRoot, sourceOrigin, projectRoot, plan, config);
    }

    static void RemoveEmptyDirectories(string root)
    {
        if (!Directory.Exists(root))
            return;

        foreach (var directory in Directory.GetDirectories(root))
            RemoveEmptyDirectories(directory);

        if (!Directory.EnumerateFileSystemEntries(root).Any())
            Directory.Delete(root);
    }

    static void WriteState(string sourceRoot, string sourceOrigin, string projectRoot, UpdatePlan plan, ProjectConfig config)
    {
        var stateDirectory = Path.Combine(projectRoot, ".solodotnetharness");
        Directory.CreateDirectory(stateDirectory);
        var state = new
        {
            source = sourceOrigin,
            sourceCommit = GitCommit(sourceRoot),
            updatedAt = DateTimeOffset.UtcNow.ToString("O"),
            tools = Names(plan, ComponentKind.Tool),
            skills = Names(plan, ComponentKind.Skill),
            rules = Names(plan, ComponentKind.Rule),
            excludedTools = config.ExcludeTools.Order(StringComparer.OrdinalIgnoreCase).ToArray(),
            excludedSkills = config.ExcludeSkills.Order(StringComparer.OrdinalIgnoreCase).ToArray(),
            excludedRules = config.ExcludeRules.Order(StringComparer.OrdinalIgnoreCase).ToArray(),
        };

        File.WriteAllText(
            Path.Combine(stateDirectory, "installed.json"),
            JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
    }

    static string[] Names(UpdatePlan plan, ComponentKind kind)
        => plan.Components
            .Where(plan => plan.Component.Kind == kind)
            .Select(plan => plan.Component.Name)
            .ToArray();

    static string? GitCommit(string root)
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
            info.ArgumentList.Add(root);
            info.ArgumentList.Add("rev-parse");
            info.ArgumentList.Add("HEAD");

            using var process = Process.Start(info);
            if (process is null)
                return null;

            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            return process.ExitCode == 0 ? output : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
