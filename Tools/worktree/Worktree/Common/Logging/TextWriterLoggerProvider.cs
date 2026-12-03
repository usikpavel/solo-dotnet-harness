using Microsoft.Extensions.Logging;

namespace Worktree.Common.Logging;

/// <summary>
/// Провайдер лога в переданный поток: stderr по умолчанию или файл (`--log`). Вывод CLI в stdout
/// не смешивается с логом, поэтому `--json` остаётся машиночитаемым.
/// </summary>
public sealed class TextWriterLoggerProvider(TextWriter writer, LogLevel minLevel) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new TextWriterLogger(categoryName, writer, minLevel);

    public void Dispose()
    {
        // Поток принадлежит вызывающему: stderr закрывать нельзя, файл закроет Program.
    }
}

internal sealed class TextWriterLogger(string category, TextWriter writer, LogLevel minLevel) : ILogger
{
    private readonly Lock gate = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && logLevel >= minLevel;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel))
        {
            return;
        }

        var line = $"{DateTimeOffset.Now:HH:mm:ss} {Level(logLevel)} {category}: {formatter(state, exception)}";
        lock (gate)
        {
            writer.WriteLine(line);
            if (exception is not null)
            {
                writer.WriteLine(exception);
            }
        }
    }

    private static string Level(LogLevel level) => level switch
    {
        LogLevel.Trace => "trc",
        LogLevel.Debug => "dbg",
        LogLevel.Information => "inf",
        LogLevel.Warning => "wrn",
        LogLevel.Error => "err",
        LogLevel.Critical => "crt",
        _ => "???",
    };
}
