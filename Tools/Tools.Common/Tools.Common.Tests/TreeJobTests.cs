using System.Diagnostics;
using TUnit.Assertions;
using TUnit.Core;
using Tools.Common.Processes;

namespace Tools.Common.Tests;

/// <summary>
/// Контейнер дерева: имя стабильно по пути, содержимое живо, пока открыт хоть один дескриптор, и умирает
/// вместе с последним. Текущий процесс в контейнер не вступает — иначе тестовый хост убил бы себя.
/// </summary>
public sealed class TreeJobTests
{
    [Test]
    public async Task NameFor_SamePathIgnoringCase_IsSame()
    {
        using var temp = new TempDirectory();

        var upper = TreeJob.NameFor(temp.Path.ToUpperInvariant());
        var lower = TreeJob.NameFor(temp.Path.ToLowerInvariant());

        await Assert.That(upper).IsEqualTo(lower);
        await Assert.That(upper.StartsWith("Local\\myl-build-", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task NameFor_DifferentRoots_Differ()
    {
        using var left = new TempDirectory();
        using var right = new TempDirectory();

        await Assert.That(TreeJob.NameFor(left.Path)).IsNotEqualTo(TreeJob.NameFor(right.Path));
    }

    [Test]
    public async Task Dispose_LastHandle_KillsContent()
    {
        using var temp = new TempDirectory();
        using var job = TreeJob.TryHold(temp.Path, out var error);
        await Assert.That(error).IsNull();

        using var child = LongRunningChild();
        await Assert.That(job!.TryAssign(child.Id, out var assignError)).IsTrue();
        await Assert.That(assignError).IsNull();

        job.Dispose();

        await Assert.That(child.WaitForExit(15_000)).IsTrue();
    }

    [Test]
    public async Task Dispose_OneOfTwoHandles_KeepsContent()
    {
        using var temp = new TempDirectory();
        using var first = TreeJob.TryHold(temp.Path, out _);
        using var second = TreeJob.TryHold(temp.Path, out _);

        using var child = LongRunningChild();
        await Assert.That(first!.TryAssign(child.Id, out _)).IsTrue();

        first.Dispose();
        await Assert.That(child.WaitForExit(1_000)).IsFalse();

        second!.Dispose();
        await Assert.That(child.WaitForExit(15_000)).IsTrue();
    }

    [Test]
    public async Task TryTerminate_ClearsContentWithoutClosingJob()
    {
        using var temp = new TempDirectory();
        using var job = TreeJob.TryHold(temp.Path, out _);

        using var child = LongRunningChild();
        await Assert.That(job!.TryAssign(child.Id, out _)).IsTrue();

        await Assert.That(TreeJob.TryTerminate(temp.Path, out var error)).IsTrue();
        await Assert.That(error).IsNull();
        await Assert.That(child.WaitForExit(15_000)).IsTrue();
    }

    [Test]
    public async Task OpenNamed_AbsentName_ReturnsNull()
    {
        var job = TreeJob.TryOpenNamed($"Local\\myl-test-{Guid.NewGuid():N}", out var error);

        await Assert.That(job).IsNull();
        await Assert.That(error).IsNull();
    }

    [Test]
    public async Task HoldNamed_KillsChildOnDispose()
    {
        using var job = TreeJob.TryHoldNamed($"Local\\myl-test-{Guid.NewGuid():N}", out var error);
        await Assert.That(error).IsNull();

        using var child = LongRunningChild();
        await Assert.That(job!.TryAssign(child.Id, out _)).IsTrue();

        job.Dispose();

        await Assert.That(child.WaitForExit(15_000)).IsTrue();
    }

    [Test]
    public async Task Adopt_UnknownProcessName_ReturnsZero()
    {
        using var temp = new TempDirectory();
        using var job = TreeJob.TryHold(temp.Path, out _);

        await Assert.That(job!.Adopt("myl-no-such-process")).IsEqualTo(0);
    }

    [Test]
    public async Task AnonymousJob_KillsContentOnDispose()
    {
        using var job = TreeJob.TryHold(null, out var error);
        await Assert.That(error).IsNull();
        await Assert.That(job.Description).IsEqualTo("анонимный");

        using var child = LongRunningChild();
        await Assert.That(job.TryAssign(child.Id, out _)).IsTrue();

        job.Dispose();

        await Assert.That(child.WaitForExit(15_000)).IsTrue();
    }

    /// <summary>Долгий процесс-пустышка: живёт минуту, если его не погасить.</summary>
    static Process LongRunningChild() =>
        Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 60 127.0.0.1 >nul")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        }) ?? throw new InvalidOperationException("не удалось запустить тестовый процесс");
}
