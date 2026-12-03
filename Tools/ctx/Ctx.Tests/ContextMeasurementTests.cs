using Ctx.Features.Context;
using TUnit.Assertions;
using TUnit.Core;

namespace Ctx.Tests;

[NotInParallel]
public sealed class ContextMeasurementTests
{
    [Test]
    public async Task Core_sums_agents_and_rules_skills_are_on_demand()
    {
        using var temp = new TempRepo();
        temp.Write("AGENTS.md", new string('a', 100));
        temp.Write(".comate/rules/one.mdr", new string('b', 50));
        temp.Write("Skills/issues/SKILL.md", new string('c', 30));
        temp.Write("MEMORY.md", new string('d', 20));

        var measurement = ContextMeasurementFactory.Measure(temp.Root, 4.0, 46080, 10);

        await Assert.That(measurement.Agents.Files).IsEqualTo(1);
        await Assert.That(measurement.Rules.Files).IsEqualTo(1);
        await Assert.That(measurement.Skills.Files).IsEqualTo(1);
        await Assert.That(measurement.Memory.Bytes).IsEqualTo(20);
        await Assert.That(measurement.CoreBytes).IsEqualTo(150);
        await Assert.That(measurement.OnDemandBytes).IsEqualTo(30);
        await Assert.That(measurement.TotalBytes).IsEqualTo(170);
        await Assert.That(measurement.WithinBudget).IsTrue();
    }

    [Test]
    public async Task Budget_is_checked_against_core_only()
    {
        using var temp = new TempRepo();
        temp.Write("AGENTS.md", new string('a', 100));

        var measurement = ContextMeasurementFactory.Measure(temp.Root, 4.0, 50, 10);

        await Assert.That(measurement.CoreBytes).IsEqualTo(100);
        await Assert.That(measurement.WithinBudget).IsFalse();
    }
}
