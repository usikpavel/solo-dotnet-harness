using System.IO.Compression;
using System.Text.Json;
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
        project.Write("Tools/worktree/Worktree/Program.cs", "old");
        project.Write("Tools/worktree/Worktree/bin/Release/artifact.dll", "old");
        project.Write("Tools/worktree/Worktree.Tests/Test.cs", "old");
        project.Write("Tools/worktree/worktree.slnx", "old");
        project.Write("Tools/worktree/global.json", "{}");
        project.Write(".config/dotnet-tools.json", "{}");

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);
        Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);

        await Assert.That(plan.MigrationRemovals).Contains("Tools/serena-dotnet");
        await Assert.That(plan.MigrationRemovals).Contains("Tools/add-copyright");
        await Assert.That(plan.MigrationRemovals).Contains("Tools/worktree/Worktree");
        await Assert.That(plan.MigrationRemovals).Contains("Tools/worktree/Worktree.Tests");
        await Assert.That(plan.MigrationRemovals).Contains("Tools/worktree/worktree.slnx");
        await Assert.That(plan.MigrationRemovals).Contains("Tools/worktree/global.json");
        await Assert.That(plan.MigrationRemovals).Contains(".config/dotnet-tools.json");
        await Assert.That(project.Exists("Tools/serena-dotnet")).IsFalse();
        await Assert.That(project.Exists("Tools/add-copyright")).IsFalse();
        await Assert.That(project.Exists("Tools/worktree/Worktree")).IsFalse();
        await Assert.That(project.Exists("Tools/worktree/Worktree.Tests")).IsFalse();
        await Assert.That(project.Exists("Tools/worktree/worktree.slnx")).IsFalse();
        await Assert.That(project.Exists("Tools/worktree/global.json")).IsFalse();
        await Assert.That(project.Exists(".config/dotnet-tools.json")).IsFalse();
    }

    [Test]
    public async Task Migration_removes_old_text_tool_sources_and_keeps_wrappers()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        (string Tool, string Dir, string Tests, string Solution)[] tools =
        [
            ("md", "Md", "Md.Tests", "md.slnx"),
            ("text-eol", "TextEol", "TextEol.Tests", "TextEol.slnx"),
            ("ps-utf8-bom", "PsUtf8Bom", "PsUtf8Bom.Tests", "ps-utf8-bom.slnx"),
            ("console-utf8", "ConsoleUtf8", "ConsoleUtf8.Tests", "console-utf8.slnx"),
            ("fetch-source", "FetchSource", "FetchSource.Tests", "fetch-source.slnx"),
        ];

        foreach (var tool in tools)
        {
            source.Write($"Tools/{tool.Tool}/run.cmd", "new");
            source.Write($"Tools/{tool.Tool}/README.md", "new");
            project.Write($"Tools/{tool.Tool}/run.cmd", "old");
            project.Write($"Tools/{tool.Tool}/README.md", "old");
            project.Write($"Tools/{tool.Tool}/{tool.Dir}/Program.cs", "old");
            project.Write($"Tools/{tool.Tool}/{tool.Dir}/bin/Release/artifact.dll", "old");
            project.Write($"Tools/{tool.Tool}/{tool.Tests}/Test.cs", "old");
            project.Write($"Tools/{tool.Tool}/{tool.Solution}", "old");
            project.Write($"Tools/{tool.Tool}/global.json", "{}");
        }

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);
        Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);

        foreach (var tool in tools)
        {
            await Assert.That(plan.MigrationRemovals).Contains($"Tools/{tool.Tool}/{tool.Dir}");
            await Assert.That(plan.MigrationRemovals).Contains($"Tools/{tool.Tool}/{tool.Tests}");
            await Assert.That(plan.MigrationRemovals).Contains($"Tools/{tool.Tool}/{tool.Solution}");
            await Assert.That(plan.MigrationRemovals).Contains($"Tools/{tool.Tool}/global.json");
            await Assert.That(project.Read($"Tools/{tool.Tool}/run.cmd")).IsEqualTo("new");
            await Assert.That(project.Read($"Tools/{tool.Tool}/README.md")).IsEqualTo("new");
            await Assert.That(project.Exists($"Tools/{tool.Tool}/{tool.Dir}")).IsFalse();
            await Assert.That(project.Exists($"Tools/{tool.Tool}/{tool.Tests}")).IsFalse();
            await Assert.That(project.Exists($"Tools/{tool.Tool}/{tool.Solution}")).IsFalse();
            await Assert.That(project.Exists($"Tools/{tool.Tool}/global.json")).IsFalse();
        }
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

    [Test]
    public async Task Same_length_different_content_is_updated()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/foo/run.cmd", "new");
        project.Write("Tools/foo/run.cmd", "old");

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);
        Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);

        await Assert.That(plan.UpdateCount).IsEqualTo(1);
        await Assert.That(project.Read("Tools/foo/run.cmd")).IsEqualTo("new");
    }

    [Test]
    public async Task Copied_files_get_current_write_time()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        var sourceUpdate = source.Write("Tools/foo/run.cmd", "new");
        var targetUpdate = project.Write("Tools/foo/run.cmd", "old");
        var sourceAdd = source.Write("Tools/foo/lib.txt", "lib");
        var snapshotTime = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(sourceUpdate, snapshotTime);
        // Старый бинарник инструмента собран позже файлов снимка — как после запуска plan перед apply.
        File.SetLastWriteTimeUtc(targetUpdate, snapshotTime.AddDays(1));
        File.SetLastWriteTimeUtc(sourceAdd, snapshotTime);

        var before = DateTime.UtcNow;
        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);
        Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);
        var after = DateTime.UtcNow;

        var added = project.FullPath("Tools/foo/lib.txt");
        await Assert.That(plan.UpdateCount).IsEqualTo(1);
        await Assert.That(plan.AddCount).IsEqualTo(1);
        await Assert.That(File.GetLastWriteTimeUtc(targetUpdate)).IsGreaterThanOrEqualTo(before);
        await Assert.That(File.GetLastWriteTimeUtc(targetUpdate)).IsLessThanOrEqualTo(after);
        await Assert.That(File.GetLastWriteTimeUtc(added)).IsGreaterThanOrEqualTo(before);
        await Assert.That(File.GetLastWriteTimeUtc(added)).IsLessThanOrEqualTo(after);
    }

    [Test]
    public async Task Scanner_takes_tools_with_launcher_and_tools_common()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/foo/run.cmd", "foo");
        source.Write("Tools/no-run/readme.txt", "no");
        source.Write("Tools/Tools.Common/README.md", "common");
        source.Write("Tools/bin/run.cmd", "bin");

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);
        var names = plan.Components.Select(item => item.Component.Name).ToArray();

        await Assert.That(names).Contains("foo");
        await Assert.That(names).Contains("Tools.Common");
        await Assert.That(names).DoesNotContain("no-run");
        await Assert.That(names).DoesNotContain("bin");
    }

    [Test]
    public async Task Project_files_and_settings_are_not_touched()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/foo/run.cmd", "new");
        var files = new[]
        {
            "AGENTS.md",
            "README.md",
            "MEMORY.md",
            "Docs/README.md",
            "Tools/README.md",
            "onboarding.md",
            ".vscode/tasks.json",
            ".comate/mcp.json",
            ".solodotnetharness/harness.json",
            ".solodotnetharness/project.json",
            "Tools/project-tool/run.cmd",
        };
        foreach (var file in files)
            project.Write(file, $"project:{file}");

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);
        Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);

        foreach (var file in files)
            await Assert.That(project.Read(file)).IsEqualTo($"project:{file}");
        await Assert.That(plan.Components.SelectMany(item => item.Changes).Any(change => files.Contains(change.RelativePath))).IsFalse();
    }

    [Test]
    public async Task Harness_update_document_is_installed_with_component()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/harness-update/run.cmd", "run");
        source.Write("Tools/harness-update/README.md", "[Конфигурация](Конфигурация харнесса.md)");
        source.Write("Tools/harness-update/Конфигурация харнесса.md", "doc");

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);
        Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);

        await Assert.That(project.Exists("Tools/harness-update/README.md")).IsTrue();
        await Assert.That(project.Exists("Tools/harness-update/Конфигурация харнесса.md")).IsTrue();
        await Assert.That(Planner.Build(source.Path, project.Path, ProjectConfig.Empty).IsEmpty).IsTrue();
    }

    [Test]
    public async Task Installed_json_contains_component_names_and_exclusions()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/foo/run.cmd", "foo");
        source.Write("Tools/bar/run.cmd", "bar");
        source.Write("Skills/skill/SKILL.md", "skill");
        source.Write(".comate/rules/x.mdr", "rule");
        var config = new ProjectConfig(
            new HashSet<string>(["bar"], StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(["skill"], StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(["x.mdr"], StringComparer.OrdinalIgnoreCase));

        var plan = Planner.Build(source.Path, project.Path, config);
        Applier.Apply(source.Path, source.Path, project.Path, plan, config);

        using var state = JsonDocument.Parse(project.Read(".solodotnetharness/installed.json"));
        var root = state.RootElement;
        await Assert.That(root.GetProperty("source").GetString()).IsEqualTo(source.Path);
        await Assert.That(root.GetProperty("tools").EnumerateArray().Select(item => item.GetString() ?? "").ToArray()).Contains("foo");
        await Assert.That(root.GetProperty("tools").EnumerateArray().Select(item => item.GetString() ?? "").ToArray()).DoesNotContain("bar");
        await Assert.That(root.GetProperty("excludedTools").EnumerateArray().Select(item => item.GetString() ?? "").ToArray()).Contains("bar");
        await Assert.That(root.GetProperty("excludedSkills").EnumerateArray().Select(item => item.GetString() ?? "").ToArray()).Contains("skill");
        await Assert.That(root.GetProperty("excludedRules").EnumerateArray().Select(item => item.GetString() ?? "").ToArray()).Contains("x.mdr");
    }

    [Test]
    public async Task Busy_file_stops_apply_before_changes()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/aaa/run.cmd", "run");
        source.Write("Tools/aaa/a.txt", "new-a");
        source.Write("Tools/zzz/run.cmd", "run");
        source.Write("Tools/zzz/busy.txt", "new-busy");
        project.Write("Tools/aaa/run.cmd", "run");
        project.Write("Tools/aaa/a.txt", "old-a");
        project.Write("Tools/zzz/run.cmd", "run");
        project.Write("Tools/zzz/busy.txt", "old-busy");

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);

        using (new FileStream(project.FullPath("Tools/zzz/busy.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var exception = await Assert.ThrowsAsync<IOException>(() =>
            {
                Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);
                return Task.CompletedTask;
            });

            await Assert.That(exception?.Message ?? "").Contains("Tools/zzz/busy.txt");
            await Assert.That(project.Read("Tools/aaa/a.txt")).IsEqualTo("old-a");
            await Assert.That(project.Exists(".solodotnetharness/installed.json")).IsFalse();
        }

        await Assert.That(project.Read("Tools/zzz/busy.txt")).IsEqualTo("old-busy");

        Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);

        await Assert.That(project.Read("Tools/aaa/a.txt")).IsEqualTo("new-a");
        await Assert.That(project.Read("Tools/zzz/busy.txt")).IsEqualTo("new-busy");
        await Assert.That(project.Exists(".solodotnetharness/installed.json")).IsTrue();
    }

    [Test]
    public async Task Busy_migration_file_stops_apply_before_changes()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/foo/run.cmd", "run");
        source.Write("Tools/foo/a.txt", "new-a");
        project.Write("Tools/foo/run.cmd", "run");
        project.Write("Tools/foo/a.txt", "old-a");
        project.Write("Tools/serena-dotnet/vendor.txt", "old");

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);

        using (new FileStream(project.FullPath("Tools/serena-dotnet/vendor.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var exception = await Assert.ThrowsAsync<IOException>(() =>
            {
                Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);
                return Task.CompletedTask;
            });

            await Assert.That(exception?.Message ?? "").Contains("Tools/serena-dotnet/vendor.txt");
            await Assert.That(project.Read("Tools/foo/a.txt")).IsEqualTo("old-a");
        }

        Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);

        await Assert.That(project.Read("Tools/foo/a.txt")).IsEqualTo("new-a");
        await Assert.That(project.Exists("Tools/serena-dotnet")).IsFalse();
    }

    const string HookExample = """
        {
          "hooks": {
            "Stop": [
              {
                "hooks": [
                  {
                    "type": "command",
                    "command": "if exist \"%WORKSPACE_DIR%\\Tools\\play-done\\run.cmd\" call \"%WORKSPACE_DIR%\\Tools\\play-done\\run.cmd\" --hook & exit /b 0",
                    "timeout": 60
                  }
                ]
              }
            ]
          }
        }
        """;

    [Test]
    public async Task Sound_hook_installs_hook_and_updates_old_agents_rule()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/play-done/hooks.example.json", HookExample);
        project.Write(".solodotnetharness/harness.json", """{"sound":"hook"}""");
        project.Write("AGENTS.md", "- Звук завершения — `play-done` последним действием.\n");

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);
        Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);

        await Assert.That(plan.SoundChanges.Any(action => action.Kind == SoundActionKind.InstallHook)).IsTrue();
        await Assert.That(plan.SoundChanges.Any(action => action.Kind == SoundActionKind.UpdateAgents)).IsTrue();
        await Assert.That(project.Exists(".comate/hooks.json")).IsTrue();
        await Assert.That(project.Read(".comate/hooks.json")).Contains("play-done");
        await Assert.That(project.Read("AGENTS.md")).Contains("sound");
        await Assert.That(project.Read("AGENTS.md")).DoesNotContain(SoundSetup.OldAgentsLine);
        await Assert.That(Planner.Build(source.Path, project.Path, ProjectConfig.Empty).IsEmpty).IsTrue();
    }

    [Test]
    public async Task Sound_hook_merges_existing_hooks()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/play-done/hooks.example.json", HookExample);
        project.Write(".solodotnetharness/harness.json", """{"sound":"hook"}""");
        project.Write("AGENTS.md", "Звук: sound в .solodotnetharness/harness.json\n");
        project.Write(".comate/hooks.json", """{"hooks":{"PreToolUse":[{"hooks":[{"type":"command","command":"echo pre"}]}]}}""");

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);
        Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);

        var hooks = project.Read(".comate/hooks.json");
        await Assert.That(hooks).Contains("PreToolUse");
        await Assert.That(hooks).Contains("play-done");
        await Assert.That(Planner.Build(source.Path, project.Path, ProjectConfig.Empty).IsEmpty).IsTrue();
    }

    [Test]
    public async Task Sound_hook_reports_followup_for_invalid_hooks_json()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/play-done/hooks.example.json", HookExample);
        project.Write(".solodotnetharness/harness.json", """{"sound":"hook"}""");
        project.Write("AGENTS.md", "Звук: sound в .solodotnetharness/harness.json\n");
        project.Write(".comate/hooks.json", "{ invalid");

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);

        await Assert.That(plan.FollowUps.Any(message => message.Contains(".comate/hooks.json"))).IsTrue();
        await Assert.That(plan.SoundChanges.Any(action => action.Kind == SoundActionKind.InstallHook)).IsFalse();
        await Assert.That(project.Read(".comate/hooks.json")).IsEqualTo("{ invalid");
    }

    [Test]
    public async Task Sound_missing_reports_followup_and_changes_nothing()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        project.Write(".solodotnetharness/harness.json", """{"solution":"Source Code/Source Code.slnx"}""");

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);

        await Assert.That(plan.FollowUps.Any(message => message.Contains("sound"))).IsTrue();
        await Assert.That(plan.IsEmpty).IsTrue();
        await Assert.That(project.Exists(".comate/hooks.json")).IsFalse();
    }

    [Test]
    public async Task Sound_agent_removes_play_done_hook()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/play-done/hooks.example.json", HookExample);
        project.Write(".solodotnetharness/harness.json", """{"sound":"agent"}""");
        project.Write(".comate/hooks.json", HookExample);

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);
        Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);

        await Assert.That(plan.SoundChanges.Any(action => action.Kind == SoundActionKind.RemoveHook)).IsTrue();
        await Assert.That(project.Read(".comate/hooks.json")).DoesNotContain("play-done");
        await Assert.That(Planner.Build(source.Path, project.Path, ProjectConfig.Empty).IsEmpty).IsTrue();
    }

    [Test]
    public async Task Sound_off_removes_play_done_hook()
    {
        using var source = new TempRoot();
        using var project = new TempRoot();
        source.Write("Tools/play-done/hooks.example.json", HookExample);
        project.Write(".solodotnetharness/harness.json", """{"sound":"off"}""");
        project.Write(".comate/hooks.json", HookExample);

        var plan = Planner.Build(source.Path, project.Path, ProjectConfig.Empty);
        Applier.Apply(source.Path, source.Path, project.Path, plan, ProjectConfig.Empty);

        await Assert.That(project.Read(".comate/hooks.json")).DoesNotContain("play-done");
    }

    sealed class TempRoot : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("harness-update-").FullName;

        public string FullPath(string relative)
            => System.IO.Path.Combine(Path, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));

        public string Write(string relative, string content)
        {
            var path = FullPath(relative);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
            return path;
        }

        public string Read(string relative)
            => File.ReadAllText(FullPath(relative));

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
