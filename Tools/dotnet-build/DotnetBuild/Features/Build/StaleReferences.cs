using System.Xml.Linq;
using DotnetBuild.Common;

namespace DotnetBuild.Features.Build;

/// <summary>
/// Свежесть зависимостей при `--no-buildrefs`: `dotnet test &lt;проект&gt;` собирает только сам проект, ссылки
/// берёт из bin как есть, а полная сборка до COM-проектов не доходит (MSB4803) — ссылки остаются
/// протухшими, и тест падает с MissingMethodException/CS0006 (выглядит как дефект кода).
/// Поэтому перед прогоном пересобираем протухшие проекты замыкания ссылок (зависимости — первыми).
/// </summary>
public sealed class StaleReferences(RepoPaths paths)
{
    const string ComProjects = "^(MsOfficeHelpers|Declaracia\\.Interop)$";

    readonly Dictionary<string, IReadOnlyList<string>> _references = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Возвращает код возврата: 1 — пересборка зависимости упала.</summary>
    public int Rebuild(IReadOnlyList<string> targets, string configuration)
    {
        var buildPropsTime = NewestBuildPropsTime();
        var rebuilt = new List<string>();
        var comStale = new List<string>();

        foreach (var target in targets.Where(target => target.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var project in ReferenceOrder(target).Where(project => !SamePath(project, target)))
            {
                var name = Path.GetFileNameWithoutExtension(project);
                var directory = Path.GetDirectoryName(project)!;

                var needed = NewestSourceTime(directory);
                if (buildPropsTime > needed)
                    needed = buildPropsTime;

                foreach (var reference in References(project))
                {
                    var referenceTime = OutputDllTime(Path.GetDirectoryName(reference)!, Path.GetFileNameWithoutExtension(reference), configuration);
                    if (referenceTime is not null && referenceTime > needed)
                        needed = referenceTime.Value;
                }

                var dllTime = OutputDllTime(directory, name, configuration);
                if (dllTime is not null && needed <= dllTime)
                    continue;

                if (System.Text.RegularExpressions.Regex.IsMatch(name, ComProjects))
                {
                    comStale.Add(name);
                    continue;
                }

                Console.WriteLine($"[stale] {name}: rebuilding");
                var result = DotnetRunner.Run(
                    paths.Root,
                    ["build", project, "-c", configuration, "-nologo", "-v:m", "-t:Rebuild", "-p:BuildProjectReferences=false"],
                    paths.LogFile("stale"));

                if (result.ExitCode != 0)
                {
                    Console.WriteLine($"[stale] {name}: BUILD FAILED");
                    foreach (var line in result.Lines.TakeLast(20))
                        Console.WriteLine(line);

                    return 1;
                }

                rebuilt.Add(name);
            }
        }

        if (rebuilt.Count > 0)
            Console.WriteLine($"[stale] rebuilt: {string.Join(", ", rebuilt)}");

        if (comStale.Count > 0)
            Console.WriteLine($"[stale] COM projects - build in Visual Studio: {string.Join(", ", comStale.Distinct())}");

        return 0;
    }

    IEnumerable<string> ReferenceOrder(string project)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        Visit(project, seen, order);
        return order;
    }

    void Visit(string project, HashSet<string> seen, List<string> order)
    {
        if (!seen.Add(project))
            return;

        foreach (var reference in References(project))
            Visit(reference, seen, order);

        order.Add(project);
    }

    IReadOnlyList<string> References(string project)
    {
        if (_references.TryGetValue(project, out var cached))
            return cached;

        var directory = Path.GetDirectoryName(project)!;
        var paths = new List<string>();

        if (File.Exists(project))
        {
            var document = XDocument.Load(project);
            foreach (var node in document.Descendants("ProjectReference"))
            {
                var include = node.Attribute("Include")?.Value;
                if (string.IsNullOrEmpty(include))
                    continue;

                var full = Path.GetFullPath(Path.Combine(directory, include));
                if (File.Exists(full))
                    paths.Add(full);
            }
        }

        _references[project] = paths;
        return paths;
    }

    DateTime NewestBuildPropsTime()
    {
        var newest = DateTime.MinValue;
        foreach (var root in new[] { paths.Root, paths.SourceDir })
        {
            foreach (var name in new[] { "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props" })
            {
                var file = Path.Combine(root, name);
                if (!File.Exists(file))
                    continue;

                var time = File.GetLastWriteTime(file);
                if (time > newest)
                    newest = time;
            }
        }

        return newest;
    }

    static DateTime NewestSourceTime(string directory)
    {
        var newest = DateTime.MinValue;
        var stack = new Stack<string>();
        stack.Push(directory);

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            foreach (var sub in Directory.GetDirectories(current))
            {
                var leaf = Path.GetFileName(sub);
                if (leaf is not "bin" and not "obj")
                    stack.Push(sub);
            }

            foreach (var file in Directory.GetFiles(current))
            {
                var extension = Path.GetExtension(file);
                if (extension is not (".cs" or ".razor" or ".csproj"))
                    continue;

                var time = File.GetLastWriteTime(file);
                if (time > newest)
                    newest = time;
            }
        }

        return newest;
    }

    static DateTime? OutputDllTime(string projectDirectory, string name, string configuration)
    {
        var bin = Path.Combine(projectDirectory, "bin", configuration);
        if (!Directory.Exists(bin))
            return null;

        var dlls = Directory.EnumerateFiles(bin, name + ".dll", SearchOption.AllDirectories).ToList();
        return dlls.Count == 0 ? null : dlls.Max(File.GetLastWriteTime);
    }

    static bool SamePath(string left, string right) =>
        string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
}
