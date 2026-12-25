using System.Diagnostics;
using System.Text.Json;

namespace HarnessUpdate.Features.Update;

/// <summary>Применяет план: копирует, обновляет и удаляет файлы; пишет состояние.</summary>
public static class Applier
{
    public static void Apply(string sourceRoot, string sourceOrigin, string projectRoot, UpdatePlan plan, ProjectConfig config)
    {
        var busy = BusyPaths(projectRoot, plan);
        if (busy.Count > 0)
            throw new IOException("файлы заняты или недоступны для записи — закройте процессы и повторите: " + string.Join("; ", busy));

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
                        // File.Copy сохраняет mtime снимка: он может быть старше бинарника инструмента
                        // в проекте, и tool-run считает бинарник свежим (задача 99). Файл только что
                        // записан — ставим текущее время изменения.
                        File.SetLastWriteTimeUtc(target, DateTime.UtcNow);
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

        SoundSetup.Apply(sourceRoot, projectRoot, plan.SoundActions);
        WriteState(sourceRoot, sourceOrigin, projectRoot, plan, config);
    }

    static List<string> BusyPaths(string projectRoot, UpdatePlan plan)
    {
        var busy = new List<string>();

        foreach (var componentPlan in plan.Components)
        {
            foreach (var change in componentPlan.Changes)
            {
                if (change.Kind == ChangeKind.Add)
                    continue;
                var target = Path.Combine(projectRoot, Planner.ToSystem(change.RelativePath));
                if (IsBusy(target))
                    busy.Add(change.RelativePath);
            }
        }

        foreach (var relative in plan.MigrationRemovals)
        {
            var path = Path.Combine(projectRoot, Planner.ToSystem(relative));
            if (Directory.Exists(path))
            {
                foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                {
                    if (IsBusy(file))
                        busy.Add(Relative(projectRoot, file));
                }
            }
            else if (File.Exists(path) && IsBusy(path))
            {
                busy.Add(relative);
            }
        }

        foreach (var action in plan.SoundChanges)
        {
            var target = Path.Combine(projectRoot, Planner.ToSystem(action.RelativePath));
            if (File.Exists(target) && IsBusy(target))
                busy.Add(action.RelativePath);
        }

        var state = Path.Combine(projectRoot, ".solodotnetharness", "installed.json");
        if (File.Exists(state) && IsBusy(state))
            busy.Add(".solodotnetharness/installed.json");

        return busy;
    }

    static string Relative(string root, string path)
        => Path.GetRelativePath(root, path).Replace('\\', '/');

    static bool IsBusy(string path)
    {
        try
        {
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                return false;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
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
