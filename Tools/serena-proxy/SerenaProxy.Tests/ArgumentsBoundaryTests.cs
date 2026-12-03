using System.Diagnostics;
using System.Text.Json.Nodes;
using TUnit.Assertions;
using TUnit.Core;

namespace SerenaProxy.Tests;

/// <summary>
/// Граница «клиент / прокси» (задача 21): валидный JSON с последовательностями, на которых спотыкался
/// клиент Comate, обязан дойти до прокси; аргументы не объектом — получить понятный комментарий.
/// </summary>
[NotInParallel]
public sealed class ArgumentsBoundaryTests
{
	[Test]
	public async Task ValidJsonWithTrickySequences_ReachesProxy()
	{
		await using var proxy = ProxySession.Start();
		await proxy.InitializeAsync();

		var regexSnippet = """
			[GeneratedRegex(@"(!?\[[^\]]*\]\()(?<target><[^>]*>|[^)\s]+)(\))")]
			private static partial Regex MarkdownLink();
			""";

		(string Title, string Content)[] cases =
		[
			("скобки ]( [[ [\"", "REPRO21-1 ]( [[ [\""),
			("слэши \\[ \\] \\( \\s", "REPRO21-2 \\[ \\] \\( \\s"),
			("кавычки со скобками", "\"A[[]B\" \"]( \""),
			("C#-фрагмент из сессии", regexSnippet),
			("длинный текст ~4 КБ", "REPRO21-5 ]( [[ \\[ " + new string('A', 4096)),
		];

		foreach (var item in cases)
		{
			var response = await proxy.CallAsync(new JsonObject
			{
				["root"] = ProxySession.RepositoryRoot(),
				["relative_path"] = "Temp/21.txt",
				["content"] = item.Content,
			});

			var result = response["result"]!.AsObject();
			var text = result["content"]!.AsArray()[0]!["text"]!.GetValue<string>();

			if (result["isError"]?.GetValue<bool>() ?? false)
				throw new InvalidOperationException($"{item.Title}: прокси отказал: {text}");

			var health = JsonNode.Parse(text)!.AsObject();
			if (health["proxy"] is null)
				throw new InvalidOperationException($"{item.Title}: в ответе нет состояния прокси: {text}");
		}

		await Assert.That(proxy.LogText).Contains("REPRO21-2");
	}

	[Test]
	public async Task NonObjectArguments_ReturnActionableError()
	{
		await using var proxy = ProxySession.Start();
		await proxy.InitializeAsync();

		var response = await proxy.CallAsync(JsonValue.Create("A[[]B")!);

		var result = response["result"]!.AsObject();
		await Assert.That(result["isError"]?.GetValue<bool>() ?? false).IsTrue();

		var text = result["content"]!.AsArray()[0]!["text"]!.GetValue<string>();
		await Assert.That(text).Contains("не объектом");
		await Assert.That(text).Contains("экранируйте");
	}
}

/// <summary>Живой прокси по stdio: инициализация, вызовы инструмента и лог для проверки границы.</summary>
sealed class ProxySession : IAsyncDisposable
{
	readonly Process _process;
	readonly string _logPath;
	readonly string _sessionRoot;
	readonly Dictionary<int, JsonObject> _responses = [];
	int _nextId = 10;

	ProxySession(Process process, string logPath, string sessionRoot)
	{
		_process = process;
		_logPath = logPath;
		_sessionRoot = sessionRoot;
	}

	public static ProxySession Start(string? sessionRoot = null)
	{
		var executable = ProxyExecutable();
		var logPath = Path.Combine(Path.GetTempPath(), $"serena-proxy-tests-{Guid.NewGuid():N}.log");

		var startInfo = new ProcessStartInfo(executable)
		{
			WorkingDirectory = Path.GetDirectoryName(executable)!,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
		};
		startInfo.Environment["SERENA_PROXY_LOG"] = logPath;

		var process = Process.Start(startInfo)
			?? throw new InvalidOperationException($"не удалось запустить прокси: {executable}");

		_ = Task.Run(async () =>
		{
			try { await process.StandardError.ReadToEndAsync(); }
			catch (Exception) { /* stderr не нужен: прокси пишет в лог */ }
		});

		return new ProxySession(process, logPath, sessionRoot ?? RepositoryRoot());
	}

	public async Task<JsonObject> InitializeAsync()
	{
		var response = await WriteAndReadAsync(1, "initialize", new JsonObject
		{
			["protocolVersion"] = "2025-06-18",
			["capabilities"] = new JsonObject { ["roots"] = new JsonObject { ["listChanged"] = true } },
			["clientInfo"] = new JsonObject { ["name"] = "serena-proxy-tests", ["version"] = "1.0" },
		});

		await WriteNotificationAsync("notifications/initialized", null);
		return response;
	}

	public Task<JsonObject> CallAsync(JsonNode? arguments) => CallToolAsync("serena_health", arguments);

	public Task<JsonObject> CallToolAsync(string name, JsonNode? arguments) =>
		WriteAndReadAsync(NewId(), "tools/call", new JsonObject { ["name"] = name, ["arguments"] = arguments });

	public Task<JsonObject> ListToolsAsync(TimeSpan? timeout = null) =>
		WriteAndReadAsync(NewId(), "tools/list", null, timeout ?? TimeSpan.FromMinutes(2));

	public int NewId() => Interlocked.Increment(ref _nextId);

	public async Task WriteRequestAsync(int id, string method, JsonNode? parameters)
	{
		var message = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method };
		if (parameters is not null) { message["params"] = parameters; }
		await WriteLineAsync(message.ToJsonString());
	}

	public async Task WriteNotificationAsync(string method, JsonNode? parameters)
	{
		var message = new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method };
		if (parameters is not null) { message["params"] = parameters; }
		await WriteLineAsync(message.ToJsonString());
	}

	public bool HasResponse(int id) => _responses.ContainsKey(id);

	public Task<JsonObject> ReadResponseAsync(int id, TimeSpan? timeout = null) =>
		ReadAsync(id, timeout ?? TimeSpan.FromSeconds(30));

	public string LogText
	{
		get
		{
			if (!File.Exists(_logPath))
				return string.Empty;

			using var stream = new FileStream(_logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			using var reader = new StreamReader(stream);
			return reader.ReadToEnd();
		}
	}

	async Task<JsonObject> WriteAndReadAsync(int id, string method, JsonNode? parameters, TimeSpan? timeout = null)
	{
		await WriteRequestAsync(id, method, parameters);
		return await ReadResponseAsync(id, timeout);
	}

	async Task WriteLineAsync(string line)
	{
		await _process.StandardInput.WriteLineAsync(line);
		await _process.StandardInput.FlushAsync();
	}

	async Task<JsonObject> ReadAsync(int id, TimeSpan timeout)
	{
		if (_responses.Remove(id, out var buffered)) { return buffered; }

		while (true)
		{
			var line = await _process.StandardOutput.ReadLineAsync().WaitAsync(timeout);
			if (line is null)
				throw new InvalidOperationException("прокси закрыл stdout до ответа");

			var response = JsonNode.Parse(line)!.AsObject();

			// прокси спрашивает корни у клиента — отвечаем, как Comate, и читаем дальше
			if (response["method"]?.GetValue<string>() == "roots/list")
			{
				await WriteLineAsync(new JsonObject
				{
					["jsonrpc"] = "2.0",
					["id"] = response["id"]!.DeepClone(),
					["result"] = new JsonObject
					{
						["roots"] = new JsonArray(new JsonObject
						{
							["uri"] = new Uri(_sessionRoot).AbsoluteUri,
							["name"] = "serena-proxy-tests",
						}),
					},
				}.ToJsonString());
				continue;
			}

			if (response["id"]?.GetValue<int>() is not { } responseId) { continue; } // уведомление прокси
			if (responseId == id) { return response; }

			_responses[responseId] = response;
		}
	}

	public async ValueTask DisposeAsync()
	{
		try { _process.StandardInput.Close(); }
		catch (Exception) { /* процесс уже ушёл */ }

		try { await _process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10)); }
		catch (Exception)
		{
			if (!_process.HasExited)
				_process.Kill(entireProcessTree: true);
		}

		_process.Dispose();

		try { File.Delete(_logPath); }
		catch (IOException) { }
		catch (UnauthorizedAccessException) { }
	}

	/// <summary>Корень инструмента: у него своё решение `serena-proxy.slnx`, и файлы прокси в scope.</summary>
	public static string ToolRoot() => Path.Combine(RepositoryRoot(), "Tools", "serena-proxy");
	public static string RepositoryRoot()
	{
		for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
				return directory.FullName;
		}

		throw new InvalidOperationException($"не найден корень репозитория выше {AppContext.BaseDirectory}");
	}

	internal static string ProxyExecutable()
	{
		var output = new DirectoryInfo(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
		var configuration = output.Parent?.Name
			?? throw new InvalidOperationException($"не определить конфигурацию сборки: {AppContext.BaseDirectory}");
		var path = Path.Combine(RepositoryRoot(), "Tools", "serena-proxy", "bin", configuration, "net10.0", "serena-proxy.exe");

		if (!File.Exists(path))
			throw new FileNotFoundException($"прокси не собран: {path}");

		return path;
	}
}
