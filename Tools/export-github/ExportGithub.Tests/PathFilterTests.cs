using ExportGithub.Features.Export;
using ExportGithub.Features.Export.Dto;
using TUnit.Assertions;
using TUnit.Core;

namespace ExportGithub.Tests;

public sealed class PathFilterTests
{
    static ExportManifestDto Manifest() => new()
    {
        ExcludeDirectoryNames = ["bin", "obj", "Temp"],
        ExcludeFilePatterns = ["appsettings.*Local.json", ".env"],
        ExcludePaths = ["Docs/Публикация и релизы.md", "RnD"],
    };

    [Test]
    public async Task Directory_Is_Excluded_At_Any_Depth()
    {
        var filter = new PathFilter(Manifest());

        await Assert.That(filter.IsExcluded("Tools/issues/Issues/bin/x.dll")).IsTrue();
        await Assert.That(filter.IsExcluded("Temp/x.txt")).IsTrue();
    }

    [Test]
    public async Task Local_Settings_Are_Excluded_By_Pattern()
    {
        var filter = new PathFilter(Manifest());

        await Assert.That(filter.IsExcluded("Tools/worktree/Worktree/appsettings.Local.json")).IsTrue();
        await Assert.That(filter.IsExcluded(".env")).IsTrue();
        await Assert.That(filter.IsExcluded("Tools/worktree/Worktree/appsettings.json")).IsFalse();
    }

    [Test]
    public async Task Path_Is_Excluded_With_Subdirectories()
    {
        var filter = new PathFilter(Manifest());

        await Assert.That(filter.IsExcluded("Docs/Публикация и релизы.md")).IsTrue();
        await Assert.That(filter.IsExcluded("RnD/notes/x.md")).IsTrue();
        await Assert.That(filter.IsExcluded("Docs/README.md")).IsFalse();
    }
}
