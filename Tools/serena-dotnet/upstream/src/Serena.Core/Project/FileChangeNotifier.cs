// Copyright © 2026 Usik Pavel
// Ported from oraios/serena's LanguageServerFileChangeNotifier (src/serena/ls_manager.py):
// tells a language server which project files changed on disk since the previous poll, so a
// file created by a tool (not by the editor) is seen by the server before diagnostics run.

using Microsoft.Extensions.Logging;
using Serena.Lsp.Client;
using Serena.Lsp.Protocol.Types;

namespace Serena.Core.Project;

/// <summary>
/// Notifies one language server about source files that changed on disk since the previous
/// poll, mirroring oraios/serena's <c>LanguageServerFileChangeNotifier.poll_and_notify</c>.
/// <para>
/// Serena's own edits are announced inline (<c>didOpen</c>/<c>didChange</c>), but files created
/// or changed through other channels (a second agent, <c>git checkout</c>, a build step) are
/// invisible to a warm language server: it keeps answering from a stale file list. Polling the
/// tracked files' mtimes and sending <c>workspace/didChangeWatchedFiles</c> for the differences
/// closes that gap — without it a freshly created file gets no diagnostics at all.
/// </para>
/// </summary>
public sealed class FileChangeNotifier
{
    private readonly string _projectRoot;
    private readonly string _language;
    private readonly Func<IReadOnlyList<FileEvent>, Task> _sendChanges;
    private readonly ILogger _logger;
    private readonly object _gate = new();
    private Dictionary<string, long>? _lastSeenMtimes;

    public FileChangeNotifier(
        string projectRoot,
        string language,
        Func<IReadOnlyList<FileEvent>, Task> sendChanges,
        ILogger logger)
    {
        _projectRoot = projectRoot;
        _language = language;
        _sendChanges = sendChanges;
        _logger = logger;
    }

    /// <summary>
    /// Snapshots the tracked files' mtimes, diffs them against the previous snapshot and sends
    /// the resulting <c>workspace/didChangeWatchedFiles</c> notification. The first call only
    /// records the baseline and sends nothing, so a server start does not flood the language
    /// server with every file it already loaded. Returns the number of events sent.
    /// </summary>
    public async Task<int> PollAndNotifyAsync(
        IReadOnlyList<string> trackedRelativePaths, CancellationToken ct = default)
    {
        Dictionary<string, long> current = Snapshot(trackedRelativePaths);

        Dictionary<string, long>? previous;
        lock (_gate)
        {
            previous = _lastSeenMtimes;
            _lastSeenMtimes = current;
        }

        if (previous is null)
        {
            _logger.LogDebug(
                "File-change notifier [{Language}]: baseline of {Count} file(s)", _language, current.Count);
            return 0;
        }

        IReadOnlyList<FileEvent> changes = Diff(previous, current);
        if (changes.Count == 0)
        {
            return 0;
        }

        await _sendChanges(changes).ConfigureAwait(false);
        _logger.LogDebug(
            "File-change notifier [{Language}]: sent {Count} watched-file event(s)", _language, changes.Count);
        return changes.Count;
    }

    private Dictionary<string, long> Snapshot(IReadOnlyList<string> trackedRelativePaths)
    {
        var current = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (string relativePath in trackedRelativePaths)
        {
            var info = new FileInfo(Path.Combine(_projectRoot, relativePath));
            if (!info.Exists)
            {
                // Vanished since the listing — reported as Deleted against the previous snapshot.
                continue;
            }
            current[relativePath] = info.LastWriteTimeUtc.Ticks;
        }
        return current;
    }

    private IReadOnlyList<FileEvent> Diff(
        Dictionary<string, long> previous, Dictionary<string, long> current)
    {
        var changes = new List<FileEvent>();
        foreach (var (relativePath, mtime) in current)
        {
            if (!previous.TryGetValue(relativePath, out long previousMtime))
            {
                changes.Add(new FileEvent(ToUri(relativePath), FileChangeType.Created));
            }
            else if (previousMtime != mtime)
            {
                changes.Add(new FileEvent(ToUri(relativePath), FileChangeType.Changed));
            }
        }

        foreach (string relativePath in previous.Keys)
        {
            if (!current.ContainsKey(relativePath))
            {
                changes.Add(new FileEvent(ToUri(relativePath), FileChangeType.Deleted));
            }
        }

        return changes;
    }

    private string ToUri(string relativePath) =>
        LspClient.PathToUri(Path.Combine(_projectRoot, relativePath));
}
