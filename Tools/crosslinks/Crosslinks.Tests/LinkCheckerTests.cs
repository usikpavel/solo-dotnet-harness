using Crosslinks.Features.Check;
using TUnit.Assertions;
using TUnit.Core;

namespace Crosslinks.Tests;

public sealed class LinkCheckerTests
{
    const string DependencyUrl = "https://github.com/usikpavel/issues-mcp";
    const string ConsumerUrl = "https://github.com/usikpavel/solo-dotnet-harness";

    const string CorrectConsumer = """
        [![issues-mcp](https://img.shields.io/badge/issues--mcp-0.1.3-blueviolet)](https://github.com/usikpavel/issues-mcp)

        The tool uses [issues-mcp](https://github.com/usikpavel/issues-mcp).
        """;

    [Test]
    public async Task Consumer_with_badge_and_text_link_has_no_problems()
    {
        var problems = LinkChecker.CheckConsumer(CorrectConsumer, "issues-mcp", DependencyUrl, "0.1.3");

        await Assert.That(problems.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Consumer_without_badge_reports_missing_badge()
    {
        const string text = "The tool uses [issues-mcp](https://github.com/usikpavel/issues-mcp).";

        var problems = LinkChecker.CheckConsumer(text, "issues-mcp", DependencyUrl, "0.1.3");

        await Assert.That(problems.Any(problem => problem.Message.Contains("нет плашки"))).IsTrue();
    }

    [Test]
    public async Task Consumer_with_stale_badge_reports_line_and_versions()
    {
        const string text = """
            [![issues-mcp](https://img.shields.io/badge/issues--mcp-0.1.2-blueviolet)](https://github.com/usikpavel/issues-mcp)

            Uses [issues-mcp](https://github.com/usikpavel/issues-mcp).
            """;

        var problems = LinkChecker.CheckConsumer(text, "issues-mcp", DependencyUrl, "0.1.3");

        var stale = problems.Single(problem => problem.Message.Contains("версия 0.1.2"));
        await Assert.That(stale.Line).IsEqualTo(1);
        await Assert.That(stale.Message).Contains("0.1.3");
    }

    [Test]
    public async Task Badge_does_not_count_as_text_link()
    {
        const string text =
            "[![issues-mcp](https://img.shields.io/badge/issues--mcp-0.1.3-blueviolet)](https://github.com/usikpavel/issues-mcp)";

        var problems = LinkChecker.CheckConsumer(text, "issues-mcp", DependencyUrl, "0.1.3");

        await Assert.That(problems.Any(problem => problem.Message.Contains("нет текстовой ссылки"))).IsTrue();
    }

    [Test]
    public async Task Consumer_links_to_subpage_are_accepted()
    {
        const string text = """
            [![issues-mcp](https://img.shields.io/badge/issues--mcp-0.1.3-blueviolet)](https://github.com/usikpavel/issues-mcp)

            See [layout](https://github.com/usikpavel/issues-mcp#repository-layout).
            """;

        var problems = LinkChecker.CheckConsumer(text, "issues-mcp", DependencyUrl, "0.1.3");

        await Assert.That(problems.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Dependency_english_used_by_line_is_accepted()
    {
        const string text =
            "The tool is used by [Solo .NET Harness](https://github.com/usikpavel/solo-dotnet-harness).";

        var problems = LinkChecker.CheckDependency(text, "solo-dotnet-harness", ConsumerUrl, russian: false);

        await Assert.That(problems.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Dependency_russian_phrase_is_accepted()
    {
        const string text =
            "> **Используется в [Solo .NET Harness](https://github.com/usikpavel/solo-dotnet-harness).**";

        var problems = LinkChecker.CheckDependency(text, "solo-dotnet-harness", ConsumerUrl, russian: true);

        await Assert.That(problems.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Dependency_with_consumer_badge_reports_problem()
    {
        const string text = """
            [![solo-dotnet-harness](https://img.shields.io/badge/solo--dotnet--harness-0.3.1-blueviolet)](https://github.com/usikpavel/solo-dotnet-harness)

            > **Used by [Solo .NET Harness](https://github.com/usikpavel/solo-dotnet-harness).**
            """;

        var problems = LinkChecker.CheckDependency(text, "solo-dotnet-harness", ConsumerUrl, russian: false);

        await Assert.That(problems.Count).IsEqualTo(1);
        await Assert.That(problems[0].Line).IsEqualTo(1);
        await Assert.That(problems[0].Message).Contains("плашка solo-dotnet-harness");
    }

    [Test]
    public async Task Dependency_with_other_phrase_reports_problem()
    {
        const string text =
            "> **Built for [Solo .NET Harness](https://github.com/usikpavel/solo-dotnet-harness).**";

        var problems = LinkChecker.CheckDependency(text, "solo-dotnet-harness", ConsumerUrl, russian: false);

        await Assert.That(problems.Count).IsEqualTo(1);
        await Assert.That(problems[0].Message).Contains("Used by");
    }
}
