using TUnit.Assertions;
using TUnit.Core;
using Tools.Common.Text;

namespace Tools.Common.Tests;

public sealed class MultisetDiffTests
{
    [Test]
    public async Task Equal_Lists_Have_No_Difference()
    {
        string[] lines = ["/a@x=1", "/a/b#=2"];

        var (onlyLeft, onlyRight) = MultisetDiff.Compute(lines, lines);

        await Assert.That(onlyLeft.Count).IsEqualTo(0);
        await Assert.That(onlyRight.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Missing_And_New_Lines_Are_Separated()
    {
        string[] left = ["a", "b"];
        string[] right = ["a", "c"];

        var (onlyLeft, onlyRight) = MultisetDiff.Compute(left, right);

        await Assert.That(onlyLeft.Count).IsEqualTo(1);
        await Assert.That(onlyLeft[0]).IsEqualTo("b");
        await Assert.That(onlyRight.Count).IsEqualTo(1);
        await Assert.That(onlyRight[0]).IsEqualTo("c");
    }

    [Test]
    public async Task Repeating_Line_Is_Counted_Not_Collapsed()
    {
        string[] left = ["/a#=1", "/a#=1", "/a#=1"];
        string[] right = ["/a#=1"];

        var (onlyLeft, onlyRight) = MultisetDiff.Compute(left, right);

        await Assert.That(onlyLeft.Count).IsEqualTo(2);
        await Assert.That(onlyRight.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Order_Of_Left_Lines_Is_Kept()
    {
        string[] left = ["first", "second", "third"];
        string[] right = ["second"];

        var (onlyLeft, _) = MultisetDiff.Compute(left, right);

        await Assert.That(onlyLeft[0]).IsEqualTo("first");
        await Assert.That(onlyLeft[1]).IsEqualTo("third");
    }
}
