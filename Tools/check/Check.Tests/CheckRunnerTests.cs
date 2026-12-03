using Check.Features.Run;
using TUnit.Assertions;
using TUnit.Core;

namespace Check.Tests;

public sealed class CheckRunnerTests
{
    [Test]
    public async Task Text_files_keep_sources_and_drop_binaries()
    {
        var files = new[] { "a.cs", "b.md", "c.xlsx", "d.cmd", "e.png", "f.mdr" };

        var text = CheckRunner.TextFiles(files);

        await Assert.That(text.Count).IsEqualTo(4);
        await Assert.That(text).Contains("a.cs");
        await Assert.That(text).Contains("f.mdr");
    }

    [Test]
    public async Task Failures_are_detected()
    {
        CheckOutcome[] ok = [new("links", false, "Проблем нет.")];
        CheckOutcome[] bad = [new("links", false, "ok"), new("eol", true, "смешанные переводы строк")];

        await Assert.That(CheckRunner.HasFailures(ok)).IsFalse();
        await Assert.That(CheckRunner.HasFailures(bad)).IsTrue();
    }
}
