using Check.Features.Run;
using TUnit.Assertions;
using TUnit.Core;

namespace Check.Tests;

public sealed class CheckPrinterTests
{
    [Test]
    public async Task Render_Contains_Every_Check_And_Summary()
    {
        var text = CheckPrinter.Render(
            @"D:\repo",
            "dev",
            [
                new CheckOutcome("build", false, "инструменты собраны"),
                new CheckOutcome("links", true, "код 1: битая ссылка"),
            ]);

        await Assert.That(text).Contains("check (repo: D:\\repo, base: dev)");
        await Assert.That(text).Contains("build");
        await Assert.That(text).Contains("инструменты собраны");
        await Assert.That(text).Contains("FAIL");
        await Assert.That(text).Contains("битая ссылка");
        await Assert.That(text).Contains("summary: 1 ok, 1 failed");
    }

    [Test]
    public async Task Render_All_Green_Says_Summary_Ok()
    {
        var text = CheckPrinter.Render(@"D:\repo", "dev", [new CheckOutcome("eol", false, "Проблем нет.")]);

        await Assert.That(text).Contains("summary: 1 ok");
    }
}
