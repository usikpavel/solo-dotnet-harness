using DotnetBuild.Features.Tests;
using TUnit.Assertions;
using TUnit.Core;

namespace DotnetBuild.Tests;

public sealed class TestingPlatformFilterTests
{
    [Test]
    public async Task Empty_Filter_Gives_Empty_Tree_Filter()
    {
        await Assert.That(TestingPlatformFilter.Build(null)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Substring_Searches_Test_Name()
    {
        await Assert.That(TestingPlatformFilter.Build("Some_test"))
            .IsEqualTo("/*/*/*/*Some_test*");
    }

    [Test]
    public async Task Several_Terms_Are_Alternatives_In_The_Test_Segment()
    {
        await Assert.That(TestingPlatformFilter.Build("A, B"))
            .IsEqualTo("/*/*/*/(*A*|*B*)");
    }

    [Test]
    public async Task Exclude_Is_Rejected_For_Mtp()
    {
        await Assert.That(TestingPlatformFilter.Unsupported(null, "X")).IsNotNull();
    }

    [Test]
    public async Task VSTest_Expression_Is_Rejected_For_Mtp()
    {
        await Assert.That(TestingPlatformFilter.Unsupported("TestCategory=Unit", null)).IsNotNull();
    }

    [Test]
    public async Task Substring_Is_Supported()
    {
        await Assert.That(TestingPlatformFilter.Unsupported("Some_test", null)).IsNull();
    }
}