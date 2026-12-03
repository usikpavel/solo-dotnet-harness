using Issues.Features.Status;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

public sealed class StatusJsonTests
{
    [Test]
    public async Task Serializes_queues_and_counter()
    {
        var file = new IssueFile(112, "112. Task.md", "112. Task.md", "0112", 0, 9, "2026-09-23", true, false);
        var group = new IssueGroup(112, new[] { file }, 0, 9, "2026-09-23", true, false);

        var json = StatusJson.Serialize(StatusDto.From("dev", "issue/112-feature", new[] { group }, [], 112, 112));

        await Assert.That(json).Contains("\"inProgress\"");
        await Assert.That(json).Contains("\"number\": 112");
        await Assert.That(json).Contains("\"files\"");
        await Assert.That(json).Contains("\"counterStale\": false");
    }

    [Test]
    public async Task Marks_stale_counter()
    {
        var json = StatusJson.Serialize(StatusDto.From("dev", "dev", [], [], 10, 12));

        await Assert.That(json).Contains("\"counterStale\": true");
    }
}
