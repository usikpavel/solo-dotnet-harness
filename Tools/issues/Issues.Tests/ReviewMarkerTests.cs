using Issues.Features.Review;
using Issues.Features.Status;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

[NotInParallel]
public sealed class ReviewMarkerTests
{
    static readonly DateOnly Day = new(2026, 10, 30);

    [Test]
    public async Task Adds_Marker_To_State_Section_With_Note()
    {
        const string text = "# 211. Task\n\n## Решение\n\nтекст\n\n## Состояние работ\n\nработа идёт\n";

        var (updated, added) = ReviewMarker.Ensure(text, "слайс готов", Day);

        await Assert.That(added).IsTrue();
        await Assert.That(updated).Contains("работа идёт");
        await Assert.That(updated).Contains($"{IssueScanner.ReadyForReviewMarker} 30.10.2026: слайс готов");
        await Assert.That(updated.IndexOf("## Состояние работ", StringComparison.Ordinal))
            .IsLessThan(updated.IndexOf(IssueScanner.ReadyForReviewMarker, StringComparison.Ordinal));
    }

    [Test]
    public async Task Keeps_Text_When_Marker_Present()
    {
        const string text = "# 211. Task\n\n## Состояние работ\n\n[готово к ревью] 30.10.2026: готово\n";

        var (updated, added) = ReviewMarker.Ensure(text, null, Day);

        await Assert.That(added).IsFalse();
        await Assert.That(updated).IsEqualTo(text);
    }

    [Test]
    public async Task Ignores_Marker_Mentioned_Outside_Section()
    {
        const string text =
            "# 211. Task\n\nМаркер [готово к ревью] упомянут в таблице.\n\n## Состояние работ\n\nидёт\n";

        var (updated, added) = ReviewMarker.Ensure(text, null, Day);

        await Assert.That(added).IsTrue();
        await Assert.That(updated).Contains("идёт\n\n[готово к ревью] 30.10.2026");
    }

    [Test]
    public async Task Appends_Section_When_Missing()
    {
        const string text = "# 211. Task\n\nбез раздела\n";

        var (updated, added) = ReviewMarker.Ensure(text, null, Day);

        await Assert.That(added).IsTrue();
        await Assert.That(updated).Contains("## Состояние работ");
        await Assert.That(updated.EndsWith("[готово к ревью] 30.10.2026\n", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task Keeps_Crlf_Line_Endings()
    {
        const string text = "# 211. Task\r\n\r\n## Состояние работ\r\n\r\nидёт\r\n";

        var (updated, added) = ReviewMarker.Ensure(text, null, Day);

        await Assert.That(added).IsTrue();
        await Assert.That(updated).Contains("\r\n\r\n[готово к ревью] 30.10.2026");
        await Assert.That(updated.Replace("\r\n", string.Empty).Contains('\n')).IsFalse();
    }
}
