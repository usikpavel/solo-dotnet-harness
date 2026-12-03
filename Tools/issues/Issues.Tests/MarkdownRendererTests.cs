using Issues.Features.Ui;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

public sealed class MarkdownRendererTests
{
    [Test]
    public async Task Renders_Headings_Tables_And_Code_Blocks()
    {
        const string markdown = """
            # Заголовок

            | № | Требование |
            |---|---|
            | R1 | Список задач |

            ```csharp
            var x = 1;
            ```
            """;

        var html = MarkdownRenderer.Render(markdown);

        await Assert.That(html.Contains("<h1>Заголовок</h1>")).IsTrue();
        await Assert.That(html.Contains("<table><thead><tr><th>№</th><th>Требование</th>")).IsTrue();
        await Assert.That(html.Contains("<td>R1</td>")).IsTrue();
        await Assert.That(html.Contains("<pre><code class=\"language-csharp\">var x = 1;</code></pre>")).IsTrue();
    }

    [Test]
    public async Task RenderDocument_Splits_By_Second_Level_Headings()
    {
        const string markdown = """
            # Задача

            > лид

            Вступление.

            ## Постановка

            Текст.

            ## Критерии приёмки

            - раз
            """;

        var document = MarkdownRenderer.RenderDocument(markdown);

        await Assert.That(document.HeaderHtml.Contains("<h1>Задача</h1>")).IsTrue();
        await Assert.That(document.HeaderHtml.Contains("Вступление.")).IsTrue();
        await Assert.That(document.Sections.Count).IsEqualTo(2);
        await Assert.That(document.Sections[0].Title).IsEqualTo("Постановка");
        await Assert.That(document.Sections[0].Slug).IsEqualTo("постановка");
        await Assert.That(document.Sections[0].Html.Contains("<h2>Постановка</h2>")).IsTrue();
        await Assert.That(document.Sections[1].Html.Contains("<li>раз</li>")).IsTrue();
    }

    [Test]
    public async Task RenderDocument_Does_Not_Split_Headings_Inside_Code_Fence()
    {
        const string markdown = """
            ## Раздел

            ```markdown
            ## не заголовок
            ```
            """;

        var document = MarkdownRenderer.RenderDocument(markdown);

        await Assert.That(document.Sections.Count).IsEqualTo(1);
        await Assert.That(document.Sections[0].Html.Contains("## не заголовок")).IsTrue();
        await Assert.That(document.HeaderHtml).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task RenderDocument_Makes_Duplicate_Slugs_Unique()
    {
        const string markdown = """
            ## Ссылки

            ## Ссылки
            """;

        var document = MarkdownRenderer.RenderDocument(markdown);

        await Assert.That(document.Sections[0].Slug).IsEqualTo("ссылки");
        await Assert.That(document.Sections[1].Slug).IsEqualTo("ссылки-2");
    }

    [Test]
    public async Task RenderDocument_Collects_Third_Level_Headings_As_Subsections()
    {
        const string markdown = """
            ## Критерии приёмки

            ### Вкладки

            Текст.

            ### Список справа

            Текст.
            """;

        var document = MarkdownRenderer.RenderDocument(markdown);

        var section = document.Sections[0];
        await Assert.That(section.Subsections.Count).IsEqualTo(2);
        await Assert.That(section.Subsections[0].Title).IsEqualTo("Вкладки");
        await Assert.That(section.Subsections[0].Anchor).IsEqualTo("doc-sub-критерии-приёмки-вкладки");
        await Assert.That(section.Html.Contains("<span id=\"doc-sub-критерии-приёмки-вкладки\" class=\"doc-anchor\"></span><h3>Вкладки</h3>")).IsTrue();
        await Assert.That(section.Html.Contains("<span id=\"doc-sub-критерии-приёмки-список-справа\" class=\"doc-anchor\"></span><h3>Список справа</h3>")).IsTrue();
    }

    [Test]
    public async Task RenderDocument_Makes_Duplicate_Subsection_Anchors_Unique()
    {
        const string markdown = """
            ## Раздел

            ### Проверка

            ### Проверка
            """;

        var document = MarkdownRenderer.RenderDocument(markdown);

        await Assert.That(document.Sections[0].Subsections[0].Anchor).IsEqualTo("doc-sub-раздел-проверка");
        await Assert.That(document.Sections[0].Subsections[1].Anchor).IsEqualTo("doc-sub-раздел-проверка-2");
    }

    [Test]
    public async Task RenderDocument_Ignores_Third_Level_Headings_Inside_Code_Fence()
    {
        const string markdown = """
            ## Раздел

            ```markdown
            ### не подраздел
            ```
            """;

        var document = MarkdownRenderer.RenderDocument(markdown);

        await Assert.That(document.Sections[0].Subsections.Count).IsEqualTo(0);
    }

    [Test]
    public async Task RenderDocument_Without_Sections_Keeps_Whole_Text_In_Header()
    {
        const string markdown = """
            # Заметка

            Без второго уровня.
            """;

        var document = MarkdownRenderer.RenderDocument(markdown);

        await Assert.That(document.Sections.Count).IsEqualTo(0);
        await Assert.That(document.HeaderHtml.Contains("Без второго уровня.")).IsTrue();
    }

    [Test]
    public async Task RenderDocument_Slug_Drops_Punctuation_And_Keeps_Cyrillic()
    {
        const string markdown = "## Критерии приёмки — проверка!";

        var document = MarkdownRenderer.RenderDocument(markdown);

        await Assert.That(document.Sections[0].Slug).IsEqualTo("критерии-приёмки-проверка");
    }

    [Test]
    public async Task Renders_Nested_Lists_Inside_Item()
    {
        const string markdown = """
            - один
              - вложенный
              - ещё
            - два
            """;

        var html = MarkdownRenderer.Render(markdown);

        await Assert.That(html.Contains("<li>один<ul>")).IsTrue();
        await Assert.That(html.Contains("<li>вложенный</li>")).IsTrue();
        await Assert.That(html.Contains("<li>два</li>")).IsTrue();
    }

    [Test]
    public async Task Escapes_Raw_Html_And_Renders_External_Links()
    {
        const string markdown = """
            <script>alert('x')</script>

            [внешняя](https://example.com/page)
            """;

        var html = MarkdownRenderer.Render(markdown);

        await Assert.That(html.Contains("<script>")).IsFalse();
        await Assert.That(html.Contains("&lt;script&gt;")).IsTrue();
        await Assert.That(html.Contains(
            "<a href=\"https://example.com/page\" target=\"_blank\" rel=\"noopener noreferrer\">внешняя</a>")).IsTrue();
        await Assert.That(html.Contains("внешняя (https://example.com/page)")).IsFalse();
    }

    [Test]
    public async Task Renders_Mailto_And_File_Links()
    {
        const string markdown = """
            [почта](mailto:user@example.com)
            [акт](<file:///D:/Temp/act.html>)
            """;

        var html = MarkdownRenderer.Render(markdown);

        await Assert.That(html.Contains("<a href=\"mailto:user@example.com\">почта</a>")).IsTrue();
        await Assert.That(html.Contains(
            "<a href=\"file:///D:/Temp/act.html\" target=\"_blank\" rel=\"noopener noreferrer\">акт</a>")).IsTrue();
        await Assert.That(html.Contains("link-missing")).IsFalse();
    }

    [Test]
    public async Task Renders_File_Link_With_Fragment()
    {
        const string markdown = """[слайд 30](file:///D:/Temp/Downloads/ai-dev-live-2026-quality.html#/30)""";

        var html = MarkdownRenderer.Render(markdown);

        await Assert.That(html.Contains(
            """<a href="file:///D:/Temp/Downloads/ai-dev-live-2026-quality.html#/30" target="_blank" rel="noopener noreferrer">слайд 30</a>""")).IsTrue();
    }

    [Test]
    public async Task Marks_Links_To_Issue_Files()
    {
        const string markdown = "[188](Issues/Backlog/188. Feat — инструмент работы с worktree.md)";

        var html = MarkdownRenderer.Render(markdown);

        await Assert.That(html.Contains(
            "<a href=\"#\" data-file=\"Issues/Backlog/188. Feat — инструмент работы с worktree.md\">188 <span class=\"link-path\">Issues/Backlog/188. Feat — инструмент работы с worktree.md</span></a>")).IsTrue();
    }

    [Test]
    public async Task Strips_Angle_Brackets_From_Link_Target()
    {
        const string markdown = "[186](<186.3.6.6. Refactor - акт 1-П КС РФ - ссылки на НК вместо изменений.md>)";

        var html = MarkdownRenderer.Render(markdown);

        await Assert.That(html.Contains(
            "<a href=\"#\" data-file=\"186.3.6.6. Refactor - акт 1-П КС РФ - ссылки на НК вместо изменений.md\">186 <span class=\"link-path\">186.3.6.6. Refactor - акт 1-П КС РФ - ссылки на НК вместо изменений.md</span></a>")).IsTrue();
    }

    [Test]
    public async Task Marks_Links_To_Non_Markdown_Files()
    {
        const string markdown = "[акт](<../../Temp/acts/act-акт.1-П от 15.01.2026.html>)";

        var html = MarkdownRenderer.Render(markdown);

        await Assert.That(html.Contains(
            "<a href=\"#\" data-file=\"../../Temp/acts/act-акт.1-П от 15.01.2026.html\">акт <span class=\"link-path\">../../Temp/acts/act-акт.1-П от 15.01.2026.html</span></a>")).IsTrue();
    }

    [Test]
    public async Task Marks_Link_To_Missing_File()
    {
        using var repo = new TempRepo();
        const string markdown = "[акт](<Temp/acts/missing.html>)";

        var html = MarkdownRenderer.Render(markdown, repo.Root);

        await Assert.That(html.Contains("class=\"link-missing\"")).IsTrue();
        await Assert.That(html.Contains("</a> <span class=\"link-state\"")).IsTrue();
        await Assert.That(html.Contains("⚠</span> (файл не найден)")).IsTrue();
        await Assert.That(html.Contains("title=\"файл не найден\"")).IsTrue();
        await Assert.That(html.Contains("найти задачу")).IsFalse();
    }

    [Test]
    public async Task Leaves_Existing_File_Link_Unmarked()
    {
        using var repo = new TempRepo();
        repo.Write("Temp/acts/act.html", "<html/>");
        const string markdown = "[акт](<Temp/acts/act.html>)";

        var html = MarkdownRenderer.Render(markdown, repo.Root);

        await Assert.That(html.Contains("link-missing")).IsFalse();
        await Assert.That(html.Contains(
            "<a href=\"#\" data-file=\"Temp/acts/act.html\">акт <span class=\"link-path\">Temp/acts/act.html</span></a>")).IsTrue();
    }

    [Test]
    public async Task Renders_Quote_And_Inline_Markup()
    {
        const string markdown = """
            > цитата с **выделением**

            Текст с `кодом` и _курсивом_ и ~~зачёркнутым~~.
            """;

        var html = MarkdownRenderer.Render(markdown);

        await Assert.That(html.Contains("<blockquote><p>цитата с <strong>выделением</strong></p></blockquote>")).IsTrue();
        await Assert.That(html.Contains("<code>кодом</code>")).IsTrue();
        await Assert.That(html.Contains("<em>курсивом</em>")).IsTrue();
        await Assert.That(html.Contains("<del>зачёркнутым</del>")).IsTrue();
    }
}
