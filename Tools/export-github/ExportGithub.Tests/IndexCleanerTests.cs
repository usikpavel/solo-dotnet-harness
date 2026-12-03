using ExportGithub.Features.Export;
using TUnit.Assertions;
using TUnit.Core;

namespace ExportGithub.Tests;

public sealed class IndexCleanerTests
{
    [Test]
    public async Task Removes_Item_With_Continuation_And_Empty_Section()
    {
        var directory = Directory.CreateTempSubdirectory("export-github-index-");
        try
        {
            var path = Path.Combine(directory.FullName, "README.md");
            await File.WriteAllLinesAsync(path,
            [
                "# Docs",
                "",
                "## О проекте",
                "",
                "- [Ценность и отличия](<Ценность и отличия.md>) — чем отличается",
                "  и кому полезен.",
                "",
                "## Разработка",
                "",
                "- [Стиль](style.md) — правила.",
            ]);

            IndexCleaner.RemoveItems(path, ["Ценность и отличия"]);

            var text = await File.ReadAllTextAsync(path);
            await Assert.That(text).DoesNotContain("Ценность");
            await Assert.That(text).DoesNotContain("## О проекте");
            await Assert.That(text).Contains("## Разработка");
            await Assert.That(text).Contains("[Стиль]");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public async Task Missing_File_Is_Noop()
    {
        var path = Path.Combine(Path.GetTempPath(), $"export-github-{Guid.NewGuid():N}.md");

        IndexCleaner.RemoveItems(path, ["любой"]);

        await Assert.That(File.Exists(path)).IsFalse();
    }
}
