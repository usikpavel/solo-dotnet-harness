using TUnit.Assertions;
using TUnit.Core;
using Worktree.Common;

namespace Worktree.Tests;

public sealed class WorktreeSettingsTests
{
    [Test]
    public async Task Local_file_overrides_non_empty_values()
    {
        var directory = Directory.CreateTempSubdirectory("worktree-settings-").FullName;
        try
        {
            Write(directory, "appsettings.json", "{\"WorktreesRoot\":\"base-root\",\"BaseBranch\":\"dev\"}");
            Write(directory, "appsettings.Local.json", "{\"WorktreesRoot\":\"local-root\",\"BaseBranch\":\"main\"}");

            var settings = WorktreeSettings.LoadFrom(directory);

            await Assert.That(settings.WorktreesRoot).IsEqualTo("local-root");
            await Assert.That(settings.BaseBranch).IsEqualTo("main");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Missing_local_file_keeps_base_values()
    {
        var directory = Directory.CreateTempSubdirectory("worktree-settings-").FullName;
        try
        {
            Write(directory, "appsettings.json", "{\"WorktreesRoot\":\"base-root\",\"BaseBranch\":\"dev\"}");

            var settings = WorktreeSettings.LoadFrom(directory);

            await Assert.That(settings.WorktreesRoot).IsEqualTo("base-root");
            await Assert.That(settings.BaseBranch).IsEqualTo("dev");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Empty_local_values_do_not_erase_base_values()
    {
        var directory = Directory.CreateTempSubdirectory("worktree-settings-").FullName;
        try
        {
            Write(directory, "appsettings.json", "{\"WorktreesRoot\":\"base-root\",\"BaseBranch\":\"dev\"}");
            Write(directory, "appsettings.Local.json", "{\"WorktreesRoot\":\"\",\"BaseBranch\":\"\"}");

            var settings = WorktreeSettings.LoadFrom(directory);

            await Assert.That(settings.WorktreesRoot).IsEqualTo("base-root");
            await Assert.That(settings.BaseBranch).IsEqualTo("dev");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Shared_local_file_applies_from_default_tree()
    {
        var root = Directory.CreateTempSubdirectory("worktree-settings-").FullName;
        try
        {
            var tree = Path.Combine(root, "default worktrees", "35-task");
            var shared = Path.Combine(root, "default");
            var relative = Path.Combine("Tools", "worktree", "Worktree", "bin", "Release", "net10.0");
            Write(Path.Combine(tree, relative), "appsettings.json", "{\"WorktreesRoot\":\"\",\"BaseBranch\":\"dev\"}");
            Write(Path.Combine(shared, relative), "appsettings.Local.json", "{\"WorktreesRoot\":\"shared-root\"}");

            var settings = WorktreeSettings.LoadForTree(Path.Combine(tree, relative), tree, shared);

            await Assert.That(settings.WorktreesRoot).IsEqualTo("shared-root");
            await Assert.That(settings.BaseBranch).IsEqualTo("dev");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Own_local_file_wins_over_shared()
    {
        var root = Directory.CreateTempSubdirectory("worktree-settings-").FullName;
        try
        {
            var tree = Path.Combine(root, "default worktrees", "35-task");
            var shared = Path.Combine(root, "default");
            var relative = Path.Combine("Tools", "worktree", "Worktree", "bin", "Release", "net10.0");
            Write(Path.Combine(tree, relative), "appsettings.json", "{\"WorktreesRoot\":\"base-root\",\"BaseBranch\":\"dev\"}");
            Write(Path.Combine(tree, relative), "appsettings.Local.json", "{\"WorktreesRoot\":\"own-root\"}");
            Write(Path.Combine(shared, relative), "appsettings.Local.json", "{\"WorktreesRoot\":\"shared-root\"}");

            var settings = WorktreeSettings.LoadForTree(Path.Combine(tree, relative), tree, shared);

            await Assert.That(settings.WorktreesRoot).IsEqualTo("own-root");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Shared_empty_values_keep_base_values()
    {
        var root = Directory.CreateTempSubdirectory("worktree-settings-").FullName;
        try
        {
            var tree = Path.Combine(root, "default worktrees", "35-task");
            var shared = Path.Combine(root, "default");
            var relative = Path.Combine("Tools", "worktree", "Worktree", "bin", "Release", "net10.0");
            Write(Path.Combine(tree, relative), "appsettings.json", "{\"WorktreesRoot\":\"base-root\",\"BaseBranch\":\"dev\"}");
            Write(Path.Combine(shared, relative), "appsettings.Local.json", "{\"WorktreesRoot\":\"\",\"BaseBranch\":\"\"}");

            var settings = WorktreeSettings.LoadForTree(Path.Combine(tree, relative), tree, shared);

            await Assert.That(settings.WorktreesRoot).IsEqualTo("base-root");
            await Assert.That(settings.BaseBranch).IsEqualTo("dev");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Shared_directory_repeats_exe_path_under_default_tree()
    {
        var root = Directory.CreateTempSubdirectory("worktree-settings-").FullName;
        try
        {
            var shared = Path.Combine(root, "default");
            var tree = Path.Combine(root, "default worktrees", "35-task");
            var relative = Path.Combine("Tools", "worktree", "Worktree", "bin", "Release", "net10.0");

            var sharedLocal = WorktreeSettings.SharedLocalDirectory(Path.Combine(tree, relative), tree, shared);

            await Assert.That(sharedLocal).IsEqualTo(Path.Combine(shared, relative));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task No_shared_directory_from_default_tree_or_outside_tree()
    {
        var root = Directory.CreateTempSubdirectory("worktree-settings-").FullName;
        try
        {
            var shared = Path.Combine(root, "default");
            var relative = Path.Combine("Tools", "worktree", "Worktree", "bin", "Release", "net10.0");

            var fromDefault = WorktreeSettings.SharedLocalDirectory(
                Path.Combine(shared, relative), shared, shared);
            var outsideTree = WorktreeSettings.SharedLocalDirectory(
                Path.Combine(root, "other", relative), Path.Combine(shared, "worktrees", "35-task"), shared);

            await Assert.That(fromDefault).IsNull();
            await Assert.That(outsideTree).IsNull();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Default_root_is_dotted_sibling_of_repo()
    {
        var parent = Directory.CreateTempSubdirectory("worktree-settings-").FullName;
        try
        {
            var repo = Path.Combine(parent, "repo");

            var root = WorktreeSettings.DefaultWorktreesRoot(repo);

            await Assert.That(root).IsEqualTo(Path.Combine(parent, ".repo worktrees"));
        }
        finally
        {
            Directory.Delete(parent, recursive: true);
        }
    }

    static void Write(string directory, string name, string json)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, name), json);
    }
}
