using Issues.Features.Status;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

public sealed class GitLogParserTests
{
    [Test]
    public async Task Parses_Counts_And_Last_Date()
    {
        var log = "2026-10-19\tfeat: #032 — A (#32)\n"
                  + "2026-10-18\tfix: #032 — B (#32)\n"
                  + "2026-10-17\tfeat: #030 — C (#30)\n";

        var commits = GitClient.ParseLog(log);

        await Assert.That(commits[32].Count).IsEqualTo(2);
        await Assert.That(commits[32].LastDate).IsEqualTo("2026-10-19");
        await Assert.That(commits[30].Count).IsEqualTo(1);
    }

    [Test]
    public async Task Ignores_Lines_Without_Number()
    {
        var commits = GitClient.ParseLog("2026-10-19\tchore: no issue\n");
        await Assert.That(commits).IsEmpty();
    }
}
