using Issues.Features.Status;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

[NotInParallel]
public sealed class PlanSlicesTests
{
    [Test]
    public async Task Finds_planned_slices_without_files()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var subDir = Path.Combine(root, "In Progress", "186");
        Directory.CreateDirectory(subDir);
        File.WriteAllText(
            Path.Combine(subDir, "186.3. Parent.md"),
            "# 186.3\n\n## Порядок выполнения\n\n"
            + "| Слайс | Что |\n|---|---|\n"
            + "| 186.3.1 | первый |\n"
            + "| [186.3.2](<186.3/186.3.2. Sub.md>) | второй |\n"
            + "| 190.1 | чужая задача |\n"
            + "| 1 | шаг |\n\n"
            + "## Состояние работ\n\nработа идёт\n");
        File.WriteAllText(Path.Combine(subDir, "186.3.2. Sub.md"), "# 186.3.2\n");

        try
        {
            var missing = PlanSlices.Missing(root, "In Progress");

            await Assert.That(missing.Count).IsEqualTo(1);
            await Assert.That(missing[0].ParentPath).IsEqualTo("186/186.3. Parent.md");
            await Assert.That(missing[0].Id).IsEqualTo("186.3.1");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Ignores_step_tables_without_links()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "In Progress", "186"));
        File.WriteAllText(
            Path.Combine(root, "In Progress", "186", "186.4. Parent.md"),
            "# 186.4\n\n## Порядок выполнения\n\n| Слайс | Что |\n|---|---|\n| 186.4.1 | шаг |\n| 186.4.2 | шаг |\n\n## Состояние работ\n\nработа идёт\n");

        try
        {
            var missing = PlanSlices.Missing(root, "In Progress");

            await Assert.That(missing.Count).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Ignores_rows_outside_plan_section()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "In Progress", "186"));
        File.WriteAllText(
            Path.Combine(root, "In Progress", "186", "186.3. Parent.md"),
            "# 186.3\n\n## Что-то другое\n\n| 186.3.1 | не план |\n\n## Состояние работ\n\nработа идёт\n");

        try
        {
            var missing = PlanSlices.Missing(root, "In Progress");

            await Assert.That(missing.Count).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
