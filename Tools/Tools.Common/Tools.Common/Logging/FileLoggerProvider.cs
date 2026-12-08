using System.Text;
using Microsoft.Extensions.Logging;

namespace Tools.Common.Logging;

/// <summary>
/// Пишет лог инструмента в файл (UTF-8): результат прогона должен читаться и после него.
/// Один провайдер на все инструменты `Tools/` — раньше он был скопирован в пяти местах.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    readonly object gate = new();
    readonly StreamWriter writer;
    readonly LogLevel minimumLevel;

    public FileLoggerProvider(string path, LogLevel minimumLevel = LogLevel.Information, bool append = false)
    {
        var full = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        // FileShare.ReadWrite: журнал читают и дописывают снаружи — отчёт deploy идёт в тот же файл.
        var stream = new FileStream(
            full,
            append ? FileMode.Append : FileMode.Create,
            FileAccess.Write,
            FileShare.ReadWrite);
        writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        this.minimumLevel = minimumLevel;
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    public void Dispose() => writer.Dispose();

    void Write(string line)
    {
        lock (gate)
            writer.WriteLine(line);
    }

    sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= provider.minimumLevel;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            provider.Write($"{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} [{logLevel}] {category}: {formatter(state, exception)}");
        }
    }
}
