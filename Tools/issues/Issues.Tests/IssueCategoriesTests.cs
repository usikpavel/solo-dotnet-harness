using Issues.Core.Features.Locate;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

// Категория задачи — часть имени файла: «NNN. <Категория> - <название>». Неизвестная
// или отсутствующая категория — не ошибка, а Other: старые файлы должны открываться.
public sealed class IssueCategoriesTests
{
    [Test]
    public async Task Reads_Category_After_Number()
    {
        await Assert.That(IssueCategories.FromFileName("117. Refactor - дубли AGENTS.md и памяти.md"))
            .IsEqualTo("Refactor");
        await Assert.That(IssueCategories.FromFileName("226. Arch - архитектурные границы.md"))
            .IsEqualTo("Arch");
        await Assert.That(IssueCategories.FromFileName(
                "200. Infra - категория Infra и фильтр по категориям в issues.md"))
            .IsEqualTo("Infra");
        await Assert.That(IssueCategories.FromFileName(
                "186.3.6.5.3.1. Report - сводка до и после.md"))
            .IsEqualTo("Report");
    }

    [Test]
    public async Task Reads_Category_Of_Subtask_And_Nested_Subtask()
    {
        await Assert.That(IssueCategories.FromFileName("100.1. Feat - sub.md")).IsEqualTo("Feat");
        await Assert.That(IssueCategories.FromFileName("100.2.1. Bug - nested.md")).IsEqualTo("Bug");
    }

    [Test]
    public async Task Returns_Canonical_Name_Regardless_Of_Register()
    {
        await Assert.That(IssueCategories.FromFileName("100. feat - lower.md")).IsEqualTo("Feat");
        await Assert.That(IssueCategories.FromFileName("100. INFRA - upper.md")).IsEqualTo("Infra");
    }

    [Test]
    public async Task Accepts_Hyphen_En_Dash_And_Em_Dash()
    {
        await Assert.That(IssueCategories.FromFileName("100. Feat - hyphen.md")).IsEqualTo("Feat");
        await Assert.That(IssueCategories.FromFileName("100. Docs – пример.md")).IsEqualTo("Docs");
        await Assert.That(IssueCategories.FromFileName("100. Test — пример.md")).IsEqualTo("Test");
    }

    [Test]
    public async Task Unknown_Or_Missing_Category_Is_Other()
    {
        await Assert.That(IssueCategories.FromFileName("100. Inbox - не наша категория.md"))
            .IsEqualTo(IssueCategories.Other);
        await Assert.That(IssueCategories.FromFileName("181.4. Примеры — вставленный текст главы.md"))
            .IsEqualTo(IssueCategories.Other);
        await Assert.That(IssueCategories.FromFileName("100.md")).IsEqualTo(IssueCategories.Other);
        await Assert.That(IssueCategories.FromFileName("Счётчик.md")).IsEqualTo(IssueCategories.Other);
    }

    [Test]
    public async Task Normalize_Returns_Canonical_Name_And_Rejects_Unknown()
    {
        await Assert.That(IssueCategories.Normalize("infra")).IsEqualTo("Infra");
        await Assert.That(IssueCategories.Normalize(" Other ")).IsEqualTo(IssueCategories.Other);

        var thrown = false;
        try
        {
            IssueCategories.Normalize("Inbox");
        }
        catch (ArgumentException)
        {
            thrown = true;
        }

        await Assert.That(thrown).IsTrue();
    }

    [Test]
    public async Task List_Ends_With_Other_And_Contains_Infra()
    {
        await Assert.That(IssueCategories.All[^1]).IsEqualTo(IssueCategories.Other);
        await Assert.That(IssueCategories.All.Contains("Arch")).IsTrue();
        await Assert.That(IssueCategories.All.Contains("Infra")).IsTrue();
        await Assert.That(IssueCategories.All.Contains("Report")).IsTrue();
    }

    [Test]
    public async Task List_Places_Research_Between_Infra_And_Docs()
    {
        var order = IssueCategories.All.ToList();

        await Assert.That(order.IndexOf("Research")).IsEqualTo(order.IndexOf("Infra") + 1);
        await Assert.That(order.IndexOf("Docs")).IsEqualTo(order.IndexOf("Research") + 1);
    }
}
