using DotnetBuild.Features.Output;
using TUnit.Assertions;
using TUnit.Core;

namespace DotnetBuild.Tests;

public sealed class OutputFilterTests
{
    static readonly string[] BuildLog =
    [
        "  Determining projects to restore...",
        "C:\\src\\A.cs(10,5): error CS0103: The name 'x' does not exist [C:\\src\\A.csproj]",
        "C:\\src\\B.cs(20,5): warning IDE0005: Using directive is unnecessary. [C:\\src\\B.csproj]",
        "",
        "    1 Warning(s)",
        "    1 Error(s)",
        "",
        "Build FAILED.",
    ];

    [Test]
    public async Task Build_Issues_Keep_Only_Errors_By_Default()
    {
        var issues = OutputFilter.BuildIssues(BuildLog, withWarnings: false);

        await Assert.That(issues.Count).IsEqualTo(1);
        await Assert.That(issues[0].Contains("CS0103")).IsTrue();
    }

    [Test]
    public async Task Build_Issues_Keep_Warnings_On_Request()
    {
        var issues = OutputFilter.BuildIssues(BuildLog, withWarnings: true);

        await Assert.That(issues.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Summary_Keeps_Counters_And_Verdict()
    {
        var summary = OutputFilter.Summary(BuildLog);

        await Assert.That(summary.Count).IsEqualTo(3);
        await Assert.That(summary.Any(line => line.StartsWith("Build FAILED"))).IsTrue();
    }

    [Test]
    public async Task Failed_Tests_Keep_Three_Stack_Frames()
    {
        string[] log =
        [
            "  Passed Test.A [12 ms]",
            "  Failed Test.B [34 ms]",
            "  Error Message:",
            "   Expected 1 but was 2",
            "  Stack Trace:",
            "     at Tests.B() in B.cs:line 10",
            "     at Tests.B2() in B.cs:line 20",
            "     at Tests.B3() in B.cs:line 30",
            "     at Tests.B4() in B.cs:line 40",
            "  Standard Output Messages:",
            "Failed!  - Failed: 1, Passed: 1, Skipped: 0, Total: 2",
        ];

        var lines = OutputFilter.FailedTests(log);

        await Assert.That(lines.Count(line => line.StartsWith("     at ") || line.StartsWith("  at "))).IsEqualTo(3);
        await Assert.That(lines.Any(line => line.Contains("Expected 1 but was 2"))).IsTrue();
        await Assert.That(lines.Any(line => line.StartsWith("Failed!"))).IsTrue();
        await Assert.That(lines.Any(line => line.Contains("Test.A"))).IsFalse();
    }

    [Test]
    public async Task Mtp_Failed_Tests_Are_Kept()
    {
        string[] log =
        [
            "  failed LawDb.Tests.SomeTests.Some_test [12 ms]",
            "  Error Message:",
            "   Expected 1 but was 2",
            "  Stack Trace:",
            "     at LawDb.Tests.SomeTests.Some_test() in SomeTests.cs:line 10",
            "  In process file artifacts produced:",
            "    - C:\\tmp\\report.html",
            "Test run summary: Failed! - law-db.Tests.dll (net10.0|x64)",
            "  total: 1",
        ];

        var lines = OutputFilter.FailedTests(log);

        await Assert.That(lines.Any(line => line.Contains("Some_test"))).IsTrue();
        await Assert.That(lines.Any(line => line.StartsWith("Test run summary: Failed!"))).IsTrue();
        await Assert.That(lines.Any(line => line.Contains("report.html"))).IsFalse();
    }

    [Test]
    public async Task Missing_Restore_Is_Recognized()
    {
        string[] log = ["error NETSDK1004: Assets file not found"];

        await Assert.That(OutputFilter.LooksLikeMissingRestore(log)).IsTrue();
        await Assert.That(OutputFilter.LooksLikeMissingRestore(BuildLog)).IsFalse();
    }

    [Test]
    public async Task Trim_Adds_Remainder_Line()
    {
        string[] lines = ["1", "2", "3", "4"];

        var trimmed = CompactWriter.Trim(lines, 2);

        await Assert.That(trimmed.Count).IsEqualTo(3);
        await Assert.That(trimmed[2]).IsEqualTo("... +2 more line(s)");
    }

    [Test]
    public async Task Trim_Keeps_List_When_It_Fits()
    {
        string[] lines = ["1", "2"];

        await Assert.That(CompactWriter.Trim(lines, 2).Count).IsEqualTo(2);
    }
}
