using Microsoft.Extensions.Logging;

namespace SerenaProxy.Logging;

/// <summary>
/// Провайдер логирования в текстовый поток: одна строка на запись, формат `{время} {уровень} {сообщение}` —
/// тот же, по которому агент разбирает отказы. Фильтр по категории позволяет не писать в файл строки
/// доступа (категория <see cref="ProxyLogFactory.AccessCategory"/>) — они идут только в консоль.
/// </summary>
sealed class TextLoggerProvider : ILoggerProvider
{
	readonly object _lock;
	readonly TextWriter _writer;
	readonly Func<string, bool> _categoryFilter;

	public TextLoggerProvider(TextWriter writer, object syncRoot, Func<string, bool>? categoryFilter = null)
	{
		_writer = writer;
		_lock = syncRoot;
		_categoryFilter = categoryFilter ?? (_ => true);
	}

	public ILogger CreateLogger(string categoryName) => new TextLogger(this, _categoryFilter(categoryName));

	public void Dispose() { }

	internal void WriteLine(string level, string message)
	{
		lock (_lock)
		{
			_writer.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {level} {message}");
			_writer.Flush();
		}
	}

	sealed class TextLogger(TextLoggerProvider provider, bool enabled) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => enabled && logLevel != LogLevel.None;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
			Func<TState, Exception?, string> formatter)
		{
			if (!IsEnabled(logLevel)) { return; }

			string message = formatter(state, exception);
			if (exception is not null && !message.Contains(exception.Message, StringComparison.Ordinal))
			{
				message = $"{message} ({exception.Message})";
			}

			provider.WriteLine(Level(logLevel), message);
		}

		static string Level(LogLevel level) => level switch
		{
			LogLevel.Trace => "TRACE",
			LogLevel.Debug => "DEBUG",
			LogLevel.Information => "INFO",
			LogLevel.Warning => "WARN",
			LogLevel.Error => "ERROR",
			LogLevel.Critical => "CRIT",
			_ => "INFO",
		};
	}
}
