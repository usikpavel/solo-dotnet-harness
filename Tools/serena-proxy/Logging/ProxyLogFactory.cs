using System.Text;
using Microsoft.Extensions.Logging;

namespace SerenaProxy.Logging;

/// <summary>
/// Собирает фабрику логирования прокси: файл (с ротацией при старте) и — в http-режиме — консоль.
/// В stdio-режиме консольный провайдер не подключается: stdout — канал MCP, лишний текст его ломает.
/// Строки доступа (категория <see cref="AccessCategory"/>) идут только в консоль.
/// </summary>
static class ProxyLogFactory
{
	/// <summary>Категория строк доступа в стиле uvicorn: в файл не пишутся, только в консоль.</summary>
	public const string AccessCategory = "Access";

	const long MaxBytes = 5 * 1024 * 1024;

	public static ILoggerFactory Create(string logPath, bool console)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(logPath) ?? ".");
		Rotate(logPath);

		var syncRoot = new object();
		var file = new StreamWriter(
			new FileStream(logPath, FileMode.Append, FileAccess.Write, FileShare.Read),
			new UTF8Encoding(false)) { AutoFlush = true };

		return LoggerFactory.Create(builder =>
		{
			builder.AddProvider(new TextLoggerProvider(file, syncRoot, category => category != AccessCategory));
			if (console) { builder.AddProvider(new TextLoggerProvider(Console.Out, syncRoot)); }
			builder.SetMinimumLevel(LogLevel.Information);
		});
	}

	// лог не должен расти без предела: при старте уводим большой файл в <путь>.1
	static void Rotate(string path)
	{
		try
		{
			var file = new FileInfo(path);
			if (!file.Exists || file.Length < MaxBytes) { return; }

			var archived = path + ".1";
			File.Delete(archived);
			File.Move(path, archived);
		}
		catch (IOException) { /* лог не критичен: не смогли - пишем дальше в тот же файл */ }
		catch (UnauthorizedAccessException) { }
	}
}
