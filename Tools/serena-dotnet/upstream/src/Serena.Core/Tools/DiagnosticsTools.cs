// Copyright © 2026 Usik Pavel
// Ported from oraios/serena's get_diagnostics_for_file, which upstream Serena.DotNet 0.4.0 does not ship.

using System.Text.Json;
using Serena.Lsp;
using Serena.Lsp.Client;
using Serena.Lsp.Protocol.Types;

namespace Serena.Core.Tools;

/// <summary>
/// Reports the diagnostics the language server holds for one file.
/// <para>
/// The file is opened and re-sent so the server recomputes, then the pushed diagnostics are
/// awaited with a timeout. A timeout or an unavailable server is reported as "unknown" and
/// never as "no problems": an empty list always means the server really reported nothing.
/// </para>
/// </summary>
public sealed class GetDiagnosticsForFileTool : ToolBase
{
    private const int DefaultTimeoutSeconds = 30;
    private const int MaxTimeoutSeconds = 600;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public GetDiagnosticsForFileTool(IToolContext context) : base(context) { }

    public override string Name => "get_diagnostics_for_file";

    public override string Description =>
        "Gets diagnostics (errors, warnings, information, hints) for one file from the language server. " +
        "The file is opened and re-sent so the server recomputes it, then the diagnostics it pushes are " +
        "awaited with a timeout. If the server is not available, or reports nothing in time, the answer " +
        "says so explicitly — an empty list means the server reported no problems.";

    protected override IReadOnlyList<ToolParameter> ExtractParameters() =>
    [
        new("relative_path", "The relative path to the file to inspect.", typeof(string), Required: true),
        new("start_line", "The first 0-based line to include. Defaults to 0.", typeof(int), Required: false, DefaultValue: 0),
        new("end_line", "The last 0-based line to include. Defaults to -1 (end of file).", typeof(int), Required: false, DefaultValue: -1),
        new("min_severity", "Lowest LSP severity to include: 1=Error, 2=Warning, 3=Information, 4=Hint. Defaults to 4.", typeof(int), Required: false, DefaultValue: (int)DiagnosticSeverity.Hint),
        new("timeout_seconds", "How long to wait for the language server to report. Defaults to 30, at most 600.", typeof(int), Required: false, DefaultValue: DefaultTimeoutSeconds),
        new("max_answer_chars", "Max characters for the result. -1 for default; the text is truncated with a note.", typeof(int), Required: false, DefaultValue: -1),
    ];

    protected override async Task<string> ApplyAsync(IReadOnlyDictionary<string, object?> arguments, CancellationToken ct)
    {
        string relativePath = GetOptional(arguments, "relative_path", "");
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return "relative_path is required";
        }

        int startLine = GetOptional(arguments, "start_line", 0);
        int endLine = GetOptional(arguments, "end_line", -1);
        int minSeverity = GetOptional(arguments, "min_severity", (int)DiagnosticSeverity.Hint);
        int timeoutSeconds = GetOptional(arguments, "timeout_seconds", DefaultTimeoutSeconds);
        int maxAnswerChars = GetOptional(arguments, "max_answer_chars", -1);

        string? validationError = ValidateArguments(startLine, endLine, minSeverity, timeoutSeconds, maxAnswerChars);
        if (validationError is not null)
        {
            return validationError;
        }

        string absolutePath;
        try
        {
            absolutePath = ResolvePath(relativePath);
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException)
        {
            return ex.Message;
        }

        if (!File.Exists(absolutePath))
        {
            return $"File not found: {relativePath}";
        }

        LspClient? client;
        try
        {
            client = await Context.Agent.GetLanguageServerForFileAsync(absolutePath, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Roslyn refuses to open an unscoped large workspace, and warmup can time out:
            // the answer must say "unknown", never "no problems".
            return UnknownResult(relativePath, ex.Message);
        }

        if (client is null)
        {
            return UnknownResult(relativePath, "No language server available. Check the languages configured for this project.");
        }

        var readiness = Context.Agent.GetLanguageServerReadyState(client.Language);

        // перед запросом сообщаем языку об изменениях на диске (аналог oraios ls_sync_file_system_changes):
        // файл, созданный инструментом, для «тёплого» языка иначе не существует, и отчёт приходит пустым
        await Context.Agent.SyncFileSystemChangesAsync(ct);

        IReadOnlyList<Diagnostic>? diagnostics =
            await client.RequestDiagnosticsAsync(absolutePath, TimeSpan.FromSeconds(timeoutSeconds), ct);

        // при состоянии Partial язык может ещё перестраивать проект: пустой отчёт сразу после
        // открытия файла бывает ложным, поэтому переспрашиваем, прежде чем сказать «ошибок нет»
        for (var attempt = 0;
             attempt < 2 && diagnostics is { Count: 0 } && readiness.State == WorkspaceReadyState.Partial;
             attempt++)
        {
            await Task.Delay(TimeSpan.FromSeconds(1), ct);
            diagnostics = await client.RequestDiagnosticsAsync(absolutePath, TimeSpan.FromSeconds(timeoutSeconds), ct);
        }

        if (diagnostics is null)
        {
            return JsonSerializer.Serialize(
                new Dictionary<string, object?>
                {
                    ["file"] = relativePath,
                    ["status"] = "unknown",
                    ["language_server_state"] = readiness.State.ToString(),
                    ["message"] =
                        $"The language server reported nothing for this file within {timeoutSeconds}s. " +
                        "This is NOT the same as 'no problems': the workspace may still be loading. " +
                        "Call get_language_server_status, then retry.",
                },
                JsonOptions);
        }

        var filtered = diagnostics
            .Where(diagnostic => diagnostic.Severity is not null && (int)diagnostic.Severity.Value <= minSeverity)
            .Where(diagnostic => diagnostic.Range.Start.Line >= startLine)
            .Where(diagnostic => endLine == -1 || diagnostic.Range.Start.Line <= endLine)
            .OrderBy(diagnostic => diagnostic.Range.Start.Line)
            .ThenBy(diagnostic => diagnostic.Range.Start.Character)
            .ToList();

        var bySeverity = filtered
            .GroupBy(diagnostic => diagnostic.Severity!.Value.ToString())
            .ToDictionary(
                group => group.Key,
                group => (object?)group.Select(diagnostic => new Dictionary<string, object?>
                {
                    ["line"] = diagnostic.Range.Start.Line,
                    ["character"] = diagnostic.Range.Start.Character,
                    ["message"] = diagnostic.Message,
                    ["code"] = diagnostic.Code?.ToString(),
                    ["source"] = diagnostic.Source,
                }).ToList());

        string result = JsonSerializer.Serialize(
            new Dictionary<string, object?>
            {
                ["file"] = relativePath,
                ["status"] = "reported",
                ["language_server_state"] = readiness.State.ToString(),
                ["min_severity"] = minSeverity,
                ["total"] = filtered.Count,
                ["diagnostics"] = bySeverity,
            },
            JsonOptions);

        return LimitLength(result, maxAnswerChars);
    }

    private static string UnknownResult(string relativePath, string message) =>
        JsonSerializer.Serialize(
            new Dictionary<string, object?>
            {
                ["file"] = relativePath,
                ["status"] = "unknown",
                ["message"] = message,
            },
            JsonOptions);

    private static string? ValidateArguments(int startLine, int endLine, int minSeverity, int timeoutSeconds, int maxAnswerChars)
    {
        if (startLine < 0)
        {
            return "start_line must be 0 or greater";
        }

        if (endLine != -1 && endLine < startLine)
        {
            return "end_line must be -1 or not less than start_line";
        }

        if (minSeverity is < 1 or > 4)
        {
            return "min_severity must be 1..4 (1=Error, 2=Warning, 3=Information, 4=Hint)";
        }

        if (timeoutSeconds < 1 || timeoutSeconds > MaxTimeoutSeconds)
        {
            return $"timeout_seconds must be 1..{MaxTimeoutSeconds}";
        }

        if (maxAnswerChars < -1)
        {
            return "max_answer_chars must be -1 or a positive integer";
        }

        return null;
    }
}
