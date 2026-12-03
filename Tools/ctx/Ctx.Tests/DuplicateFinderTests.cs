using Ctx.Features.Context;
using TUnit.Assertions;
using TUnit.Core;

namespace Ctx.Tests;

[NotInParallel]
public sealed class DuplicateFinderTests
{
    [Test]
    public async Task Finds_same_line_in_two_files()
    {
        using var temp = new TempRepo();
        var first = temp.Write("AGENTS.md", "Общая строка правила, достаточно длинная для сравнения дублей.\n");
        var second = temp.Write("Skills/issues/SKILL.md", "Общая строка  правила, достаточно длинная для сравнения дублей.\n");

        var report = DuplicateFinder.Find([first, second], temp.Root, 10);

        await Assert.That(report.Total).IsEqualTo(1);
        await Assert.That(report.Examples[0].Locations.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Ignores_headings_tables_and_short_lines()
    {
        using var temp = new TempRepo();
        var first = temp.Write("AGENTS.md", "## Заголовок\n| колонка | колонка |\nкороткая строка\n");
        var second = temp.Write("MEMORY.md", "## Заголовок\n| колонка | колонка |\nкороткая строка\n");

        var report = DuplicateFinder.Find([first, second], temp.Root, 10);

        await Assert.That(report.Total).IsEqualTo(0);
    }
}
