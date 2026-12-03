// Copyright © 2026 Usik Pavel
using Microsoft.Extensions.Logging.Abstractions;
using Serena.Core.Project;
using Serena.Lsp.Protocol.Types;

namespace Serena.Core.Tests;

/// <summary>
/// Covers <see cref="FileChangeNotifier"/> — the port of oraios/serena's file-change notifier.
/// The language-server round trip is exercised through the proxy (selftest); here the mtime diff
/// and the "first poll only records the baseline" rule are pinned.
/// </summary>
public sealed class FileChangeNotifierTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "serena-notifier-" + Guid.NewGuid().ToString("N"));
    private readonly List<IReadOnlyList<FileEvent>> _sent = [];

    public FileChangeNotifierTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task FirstPoll_OnlyRecordsBaseline()
    {
        Write("A.cs", "class A {}");
        var notifier = CreateNotifier();

        int sent = await notifier.PollAndNotifyAsync(["A.cs"]);

        Assert.Equal(0, sent);
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task NewFile_IsReportedAsCreated()
    {
        Write("A.cs", "class A {}");
        var notifier = CreateNotifier();
        await notifier.PollAndNotifyAsync(["A.cs"]);

        Write("B.cs", "class B {}");
        int sent = await notifier.PollAndNotifyAsync(["A.cs", "B.cs"]);

        Assert.Equal(1, sent);
        FileEvent change = Assert.Single(Assert.Single(_sent));
        Assert.Equal(FileChangeType.Created, change.Type);
        Assert.EndsWith("B.cs", change.Uri);
    }

    [Fact]
    public async Task TouchedFile_IsReportedAsChanged()
    {
        Write("A.cs", "class A {}");
        var notifier = CreateNotifier();
        await notifier.PollAndNotifyAsync(["A.cs"]);

        File.SetLastWriteTimeUtc(Path.Combine(_root, "A.cs"), DateTime.UtcNow.AddMinutes(1));
        int sent = await notifier.PollAndNotifyAsync(["A.cs"]);

        Assert.Equal(1, sent);
        Assert.Equal(FileChangeType.Changed, Assert.Single(_sent)[0].Type);
    }

    [Fact]
    public async Task RemovedFile_IsReportedAsDeleted()
    {
        Write("A.cs", "class A {}");
        Write("B.cs", "class B {}");
        var notifier = CreateNotifier();
        await notifier.PollAndNotifyAsync(["A.cs", "B.cs"]);

        File.Delete(Path.Combine(_root, "B.cs"));
        int sent = await notifier.PollAndNotifyAsync(["A.cs", "B.cs"]);

        Assert.Equal(1, sent);
        Assert.Equal(FileChangeType.Deleted, Assert.Single(_sent)[0].Type);
    }

    [Fact]
    public async Task UnchangedFiles_SendNothing()
    {
        Write("A.cs", "class A {}");
        var notifier = CreateNotifier();
        await notifier.PollAndNotifyAsync(["A.cs"]);

        int sent = await notifier.PollAndNotifyAsync(["A.cs"]);

        Assert.Equal(0, sent);
        Assert.Empty(_sent);
    }

    private FileChangeNotifier CreateNotifier() =>
        new(
            _root,
            "csharp",
            changes =>
            {
                _sent.Add(changes);
                return Task.CompletedTask;
            },
            NullLogger.Instance);

    private void Write(string relativePath, string content) =>
        File.WriteAllText(Path.Combine(_root, relativePath), content);
}
