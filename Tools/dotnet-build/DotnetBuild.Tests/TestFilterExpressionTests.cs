using DotnetBuild.Features.Tests;
using TUnit.Assertions;
using TUnit.Core;

namespace DotnetBuild.Tests;

public sealed class TestFilterExpressionTests
{
    [Test]
    public async Task Empty_Filter_Gives_Empty_Expression()
    {
        await Assert.That(TestFilterExpression.Build(null, null)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Substring_Becomes_FullyQualifiedName()
    {
        await Assert.That(TestFilterExpression.Build("DiffFastTests.Total", null))
            .IsEqualTo("FullyQualifiedName~DiffFastTests.Total");
    }

    [Test]
    public async Task VSTest_Operator_Is_Kept_As_Is()
    {
        await Assert.That(TestFilterExpression.Build("TestCategory=Unit", null)).IsEqualTo("TestCategory=Unit");
    }

    [Test]
    public async Task Several_Terms_Are_Joined_With_Or()
    {
        await Assert.That(TestFilterExpression.Build("A, B", null)).IsEqualTo("FullyQualifiedName~A|FullyQualifiedName~B");
    }

    [Test]
    public async Task Exclude_Is_Joined_With_And()
    {
        await Assert.That(TestFilterExpression.Build("A", "X,Y"))
            .IsEqualTo("(FullyQualifiedName~A)&FullyQualifiedName!~X&FullyQualifiedName!~Y");
    }

    [Test]
    public async Task Exclude_Without_Filter_Stands_Alone()
    {
        await Assert.That(TestFilterExpression.Build(null, "X")).IsEqualTo("FullyQualifiedName!~X");
    }
}
