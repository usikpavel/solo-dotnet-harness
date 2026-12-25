using System.Security.Cryptography;

namespace HarnessUpdate.Features.Update;

/// <summary>Сравнивает снимок харнесса с проектом и строит план без записи.</summary>
public static class Planner
{
    public static readonly string[] IgnoredDirectories = ["bin", "obj", ".out", "TestResults", ".vs", ".serena"];

    public static UpdatePlan Build(string sourceRoot, string projectRoot, ProjectConfig config)
    {
        var (components, excluded) = ComponentScanner.Scan(sourceRoot, config);
        var plans = components.Select(component => PlanComponent(sourceRoot, projectRoot, component)).ToList();
        var migrations = Migration.Paths(projectRoot).ToList();
        var soundActions = SoundSetup.Plan(sourceRoot, projectRoot, config);
        return new UpdatePlan(plans, excluded, migrations, soundActions);
    }

    static ComponentPlan PlanComponent(string sourceRoot, string projectRoot, Component component)
    {
        var changes = new List<FileChange>();
        var sourceFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var relativeRoot in component.RelativePaths)
        {
            var sourcePath = Path.Combine(sourceRoot, ToSystem(relativeRoot));
            if (File.Exists(sourcePath))
            {
                sourceFiles.Add(relativeRoot);
                var targetFile = Path.Combine(projectRoot, ToSystem(relativeRoot));
                if (!File.Exists(targetFile))
                    changes.Add(new FileChange(relativeRoot, ChangeKind.Add));
                else if (!SameContent(sourcePath, targetFile))
                    changes.Add(new FileChange(relativeRoot, ChangeKind.Update));
                continue;
            }

            if (!Directory.Exists(sourcePath))
                continue;

            var sourceDirectory = sourcePath;
            foreach (var sourceFile in Files(sourceDirectory))
            {
                var relative = $"{relativeRoot.TrimEnd('/')}/{Path.GetRelativePath(sourceDirectory, sourceFile).Replace('\\', '/')}";
                sourceFiles.Add(relative);
                var targetFile = Path.Combine(projectRoot, ToSystem(relative));
                if (!File.Exists(targetFile))
                    changes.Add(new FileChange(relative, ChangeKind.Add));
                else if (!SameContent(sourceFile, targetFile))
                    changes.Add(new FileChange(relative, ChangeKind.Update));
            }

            var targetDirectory = Path.Combine(projectRoot, ToSystem(relativeRoot));
            if (!Directory.Exists(targetDirectory))
                continue;

            foreach (var targetFile in Files(targetDirectory))
            {
                var relative = $"{relativeRoot.TrimEnd('/')}/{Path.GetRelativePath(targetDirectory, targetFile).Replace('\\', '/')}";
                if (!sourceFiles.Contains(relative))
                    changes.Add(new FileChange(relative, ChangeKind.Delete));
            }
        }

        return new ComponentPlan(component, changes);
    }

    public static IEnumerable<string> Files(string root)
    {
        foreach (var file in Directory.GetFiles(root))
            yield return file;

        foreach (var directory in Directory.GetDirectories(root))
        {
            if (IgnoredDirectories.Contains(Path.GetFileName(directory), StringComparer.OrdinalIgnoreCase))
                continue;
            foreach (var file in Files(directory))
                yield return file;
        }
    }

    static bool SameContent(string left, string right)
    {
        var leftInfo = new FileInfo(left);
        var rightInfo = new FileInfo(right);
        if (leftInfo.Length != rightInfo.Length)
            return false;
        return Hash(left) == Hash(right);
    }

    static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    public static string ToSystem(string relative) => relative.Replace('/', Path.DirectorySeparatorChar);
}
