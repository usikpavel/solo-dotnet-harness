using System.Diagnostics;
using System.Text;

namespace SerenaProxy.Tests;

/// <summary>
/// Запуск CLI-команды прокси отдельным процессом: аргументы, код возврата и общий вывод (stdout+stderr)
/// в UTF-8. Нужен тестам `prune`, `restart` и `stop`: это команды того же exe, что и MCP-сервер.
/// </summary>
static class ProxyCli
{
	public static async Task<(int ExitCode, string Output)> RunAsync(params string[] arguments)
	{
		var executable = ProxySession.ProxyExecutable();
		var startInfo = new ProcessStartInfo(executable)
		{
			WorkingDirectory = Path.GetDirectoryName(executable)!,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
			StandardOutputEncoding = new UTF8Encoding(false),
			StandardErrorEncoding = new UTF8Encoding(false),
		};
		foreach (var argument in arguments) { startInfo.ArgumentList.Add(argument); }

		using var process = Process.Start(startInfo)
			?? throw new InvalidOperationException($"не удалось запустить прокси: {executable}");

		var outputTask = process.StandardOutput.ReadToEndAsync();
		var errorTask = process.StandardError.ReadToEndAsync();
		try
		{
			await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(300));
		}
		catch (TimeoutException)
		{
			process.Kill(entireProcessTree: true);
			throw;
		}

		return (process.ExitCode, await outputTask + await errorTask);
	}
}
