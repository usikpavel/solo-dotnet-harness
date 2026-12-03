using System.Net.NetworkInformation;
using System.Text;
using Microsoft.Extensions.Logging;

namespace SerenaProxy;

/// <summary>
/// Переподключение Comate к прокси после проигранной гонки старта студии (задачи 212 и 214.6): клиент
/// подключается один раз при старте окна, а прокси поднимается позже, и повтора клиент не делает.
/// Проверено на клиенте 4.14.1: переподключение вызывает только изменение **разобранного** содержимого
/// записи сервера — смена `localhost` на `127.0.0.1` в `url`; touch файла и правка в стороне от записи
/// не срабатывают. Поэтому переключаем `url` туда и обратно: файл остаётся байт-в-байт прежним.
/// Два входа: команда `nudge` (ждёт порт, ручное средство) и self-nudge из http-транспорта.
/// </summary>
static class ComateNudge
{
	const int WaitTimeoutMs = 90_000;
	const int PollIntervalMs = 300;
	const int SettleAfterListenMs = 1_000;
	const int RestoreDelayMs = 3_000;

	static readonly object PendingGate = new();
	static (string Path, string Text, bool HasBom)? _pending;

	static ComateNudge()
	{
		// прокси могут убить в трёхсекундном окне: возвращаем файл, иначе в конфиге останется 127.0.0.1
		AppDomain.CurrentDomain.ProcessExit += (_, _) => RestorePending();
	}

	/// <summary>Команда `nudge`: дождаться порта прокси, затем переключить конфиг клиента.</summary>
	public static int Run(string? configPath, int port, ILogger log)
	{
		var path = Path.GetFullPath(configPath
			?? Path.Combine(RepoLayout.FindRepoRoot() ?? Environment.CurrentDirectory, ".comate", "mcp.json"));

		if (!WaitListening(port))
		{
			log.LogWarning("nudge: порт {Port} не открылся за {Seconds} с — конфиг не трогаю", port, WaitTimeoutMs / 1000);
			Console.WriteLine($"WARN nudge: порт {port} не открылся за {WaitTimeoutMs / 1000} с");
			return 1;
		}

		// порт открыт — клиент уже сделал свою единственную попытку и сдался
		Thread.Sleep(SettleAfterListenMs);

		return ToggleOnce(path, port, log, console: true) == Outcome.NoFile ? 1 : 0;
	}

	/// <summary>Self-nudge: порт уже слушает, конфиг берём из корня окна (`--root`).</summary>
	public static void RunSelf(string root, int port, ILogger log) =>
		ToggleOnce(Path.Combine(root, ".comate", "mcp.json"), port, log, console: false);

	/// <summary>Меняет `url` в конфиге, ждёт переподключения клиента и возвращает файл как было.</summary>
	static Outcome ToggleOnce(string path, int port, ILogger log, bool console)
	{
		if (!File.Exists(path))
		{
			log.LogInformation("nudge: файл {Path} не найден — пропускаю", path);
			if (console) { Console.WriteLine($"WARN nudge: файл {path} не найден"); }
			return Outcome.NoFile;
		}

		var (text, hasBom) = Read(path);
		var changed = Toggle(text, port);
		if (changed is null)
		{
			log.LogInformation("nudge: в {Path} нет ни localhost:{Port}, ни 127.0.0.1:{Port} — пропускаю", path, port, port);
			if (console) { Console.WriteLine($"OK nudge: в {path} менять нечего"); }
			return Outcome.Nothing;
		}

		lock (PendingGate) { _pending = (path, text, hasBom); }
		try
		{
			Write(path, changed, hasBom);
			log.LogInformation("nudge: {Path} изменён — жду переподключения Comate", path);

			// возвращаем файл в исходное состояние: второй раз клиент переподключится уже к живому прокси
			Thread.Sleep(RestoreDelayMs);
		}
		finally { RestorePending(); }

		log.LogInformation("nudge: {Path} восстановлен", path);
		if (console) { Console.WriteLine($"OK nudge: {path} — url менялся на {RestoreDelayMs / 1000} с, клиент переподключится"); }
		return Outcome.Toggled;
	}

	static void RestorePending()
	{
		(string Path, string Text, bool HasBom)? pending;
		lock (PendingGate) { pending = _pending; _pending = null; }
		if (pending is null) { return; }

		try { Write(pending.Value.Path, pending.Value.Text, pending.Value.HasBom); }
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { /* файл вернём в следующий раз */ }
	}

	// прокси поднимается параллельно с этой командой: ждём его порт, а не спим фиксированное время
	static bool WaitListening(int port)
	{
		var deadline = Environment.TickCount64 + WaitTimeoutMs;
		while (Environment.TickCount64 < deadline)
		{
			if (Listens(port)) { return true; }
			Thread.Sleep(PollIntervalMs);
		}

		return Listens(port);
	}

	static bool Listens(int port) =>
		IPGlobalProperties.GetIPGlobalProperties()
			.GetActiveTcpListeners()
			.Any(endpoint => endpoint.Port == port);

	/// <summary>Меняет знакомый фрагмент `url`; нет ни одного варианта — менять нечего (null).</summary>
	static string? Toggle(string text, int port)
	{
		var localhost = $"localhost:{port}";
		var loopback = $"127.0.0.1:{port}";

		if (text.Contains(localhost, StringComparison.Ordinal)) { return text.Replace(localhost, loopback, StringComparison.Ordinal); }
		if (text.Contains(loopback, StringComparison.Ordinal)) { return text.Replace(loopback, localhost, StringComparison.Ordinal); }

		return null;
	}

	// правим байтами: BOM и переводы строк конфига должны остаться прежними
	static (string Text, bool HasBom) Read(string path)
	{
		var bytes = File.ReadAllBytes(path);
		var hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;

		return (Encoding.UTF8.GetString(bytes, hasBom ? 3 : 0, bytes.Length - (hasBom ? 3 : 0)), hasBom);
	}

	static void Write(string path, string text, bool hasBom)
	{
		using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);

		if (hasBom) { stream.Write([0xEF, 0xBB, 0xBF]); }
		stream.Write(Encoding.UTF8.GetBytes(text));
	}

	enum Outcome
	{
		NoFile,
		Nothing,
		Toggled,
	}
}
