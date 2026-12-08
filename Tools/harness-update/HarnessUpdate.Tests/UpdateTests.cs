using System.IO.Compression;
using HarnessUpdate.Features.Update;
using TUnit.Assertions;
using TUnit.Core;

namespace HarnessUpdate.Tests;

public sealed class UpdateTests
{
    [Test]
    public async Task Default_adds_all_components()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/foo/run.cmd", "new");
        source.Write("Tools/foo/lib.txt", "lib");
        source.Write("Skills/foo/SKILL.md", "skill");
        source.Write(".comate/skills/foo/SKILL.md", "pointer");
        source.Write(".comate/rules/x.mdr", "rule");

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);
        Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);

        await Assert.That(plan.AddCount).IsEqualTo(5);
        await Assert.That(project.Exists("Tools/foo/run.cmd")).IsTrue();
        await Assert.That(project.Read("Tools/foo/run.cmd")).IsEqualTo("new");
        await Assert.That(project.Exists("Skills/foo/SKILL.md")).IsTrue();
        await Assert.That(project.Exists(".comate/skills/foo/SKILL.md")).IsTrue();
        await Assert.That(project.Exists(".comate/rules/x.mdr")).IsTrue();
        await Assert.That(project.Exists(".solodotnetharness/installed.json")).IsTrue();
    }

    [Test]
    public async Task Updates_and_deletes_only_component_files()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/foo/run.cmd", "new");
        project.Write("Tools/foo/run.cmd", "old");
        project.Write("Tools/foo/old.txt", "old");
        project.Write("Tools/bar/run.cmd", "project");

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);
        Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);

        await Assert.That(plan.UpdateCount).IsEqualTo(1);
        await Assert.That(plan.DeleteCount).IsEqualTo(1);
        await Assert.That(project.Read("Tools/foo/run.cmd")).IsEqualTo("new");
        await Assert.That(project.Exists("Tools/foo/old.txt")).IsFalse();
        await Assert.That(project.Read("Tools/bar/run.cmd")).IsEqualTo("project");
    }

    [Test]
    public async Task Exclusions_skip_components()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/foo/run.cmd", "foo");
        source.Write("Tools/bar/run.cmd", "bar");
        source.Write("Skills/foo/SKILL.md", "skill");
        source.Write(".comate/rules/x.mdr", "rule");

        var config = new ProjectConfig(
            new HashSet<string>(["foo"], StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(["foo"], StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(["x.mdr"], StringComparer.OrdinalIgnoreCase));

        var plan = Planner.Build(source.Path, project.Path, config);
        var names = plan.Components.Select(item => item.Component.Name).ToArray();

        await Assert.That(names).Contains("bar");
        await Assert.That(names).DoesNotContain("foo");
        await Assert.That(plan.Excluded).Contains("tool:foo");
        await Assert.That(plan.Excluded).Contains("skill:foo");
        await Assert.That(plan.Excluded).Contains("rule:x.mdr");
    }

    [Test]
    public async Task Migration_removes_legacy_paths()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        project.Write("Tools/serena-dotnet/vendor.txt", "old");
        project.Write("Tools/add-copyright/run.cmd", "old");
        project.Write(".config/dotnet-tools.json", "{}");

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);
        Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);

        await Assert.That(plan.MigrationRemovals).Contains("Tools/serena-dotnet");
        await Assert.That(plan.MigrationRemovals).Contains("Tools/add-copyright");
        await Assert.That(plan.MigrationRemovals).Contains(".config/dotnet-tools.json");
        await Assert.That(project.Exists("Tools/serena-dotnet")).IsFalse();
        await Assert.That(project.Exists("Tools/add-copyright")).IsFalse();
        await Assert.That(project.Exists(".config/dotnet-tools.json")).IsFalse();
    }

    [Test]
    public async Task Second_apply_has_no_changes()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/foo/run.cmd", "new");

        var first = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);
        Applier.Apply(source.Path, source.Path, project.Path, first, ProjectConfig.Empty);
        var second = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);

        await Assert.That(second.IsEmpty).IsTrue();
    }

    [Test]
    public async Task Project_config_reads_exclusions()
    {
        using var project = new TempRoot();
        project.Write(".solodotnetharness/project.json", """
            {
              "excludeTools": ["check"],
              "excludeSkills": ["build"],
              "excludeRules": ["serena-root.mdr"]
            }
            """);

        var config = ProjectConfig.Load(project.Path);

        await Assert.That(config.ExcludeTools).Contains("check");
        await Assert.That(config.ExcludeSkills).Contains("build");
        await Assert.That(config.ExcludeRules).Contains("serena-root.mdr");
    }

    [Test]
    public async Task Ignored_directories_are_not_copied()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/foo/run.cmd", "new");
        source.Write("Tools/foo/bin/hidden.dll", "bin");
        source.Write("Tools/foo/obj/hidden.txt", "obj");

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);
        Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);

        await Assert.That(project.Exists("Tools/foo/run.cmd")).IsTrue();
        await Assert.That(project.Exists("Tools/foo/bin/hidden.dll")).IsFalse();
        await Assert.That(project.Exists("Tools/foo/obj/hidden.txt")).IsFalse();
    }

    [Test]
    public async Task Zip_source_is_unpacked()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/foo/run.cmd", "new");
        var archive = source.CreateZip();

        using var snapshot = SourceSnapshot.Open(archive);
        var plan = Planner.Build(snapshot.Root, project.Path, ProjectConfig.Empty);
        Applier.Apply(snapshot.Root, snapshot.Origin, project.Path, plan, ProjectConfig.Empty);

        await Assert.That(snapshot.Origin).IsEqualTo(Path.GetFullPath(archive));
        await Assert.That(plan.AddCount).IsEqualTo(1);
        await Assert.That(project.Read("Tools/foo/run.cmd")).IsEqualTo("new");
    }

    [Test]
    public async Task Zip_with_single_root_directory_is_unpacked()
    {
        using var source = new TempRoot();
        source.Write("solo-dotnet-harness-0.2.1/Tools/foo/run.cmd", "new");
        var archive = source.CreateZip();

        using var snapshot = SourceSnapshot.Open(archive);

        await Assert.That(Path.GetFileName(snapshot.Root)).IsEqualTo("solo-dotnet-harness-0.2.1");
        await Assert.That(Directory.Exists(Path.Combine(snapshot.Root, "Tools", "foo"))).IsTrue();
    }

    sealed class TempRoot : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("harness-update-").FullName;

        public string Write(string relative, string content)
        {
            var path = System.IO.Path.Combine(Path, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
            return path;
        }

        public string Read(string relative)
            => File.ReadAllText(System.IO.Path.Combine(Path, relative.Replace('/', System.IO.Path.DirectorySeparatorChar)));

        public string CreateZip()
        {
            var archive = Path + ".zip";
            ZipFile.CreateFromDirectory(Path, archive);
            return archive;
        }

        public bool Exists(string relative)
        {
            var path = System.IO.Path.Combine(Path, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));
            return File.Exists(path) || Directory.Exists(path);
        }

        public void Dispose()
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, true);
            if (File.Exists(Path + ".zip"))
                File.Delete(Path + ".zip");
        }
    }
}
