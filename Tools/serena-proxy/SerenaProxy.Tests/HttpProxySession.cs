using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;

namespace SerenaProxy.Tests;

/// <summary>
/// HTTP-режим прокси для тестов: поднимает процесс на свободном порту, ждёт `/health`, выдаёт сессию
/// `Mcp-Session-Id` и закрывает процесс и лог в `DisposeAsync`. Лог читается с `FileShare.ReadWrite`:
/// прокси держит его открытым.
/// </summary>
sealed class HttpProxySession : IAsyncDisposable
{
	readonly Process _process;
	readonly string _logPath;
	static int _nextId = 100;

	HttpProxySession(Process process, int port, string logPath)
	{
		_process = process;
		Port = port;
		_logPath = logPath;
		Client = new HttpClient
		{
			BaseAddress = new Uri($"http://127.0.0.1:{port}/"),
			Timeout = TimeSpan.FromMinutes(3),
		};
	}

	public int Port { get; }
	public HttpClient Client { get; }
	public string? Session { get; private set; }
	public string LogPath => _logPath;

	public static async Task<HttpProxySession> StartAsync(string root)
	{
		var executable = ProxySession.ProxyExecutable();
		var port = FreePort();
		var logPath = Path.Combine(Path.GetTempPath(), $"serena-proxy-http-{Guid.NewGuid():N}.log");

		var startInfo = new ProcessStartInfo(executable)
		{
			WorkingDirectory = Path.GetDirectoryName(executable)!,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
		};
		foreach (var argument in new[]
		{
			"--transport", "http", "--port", port.ToString(), "--root", root, "--self-nudge", "off",
		})
			startInfo.ArgumentList.Add(argument);
		startInfo.Environment["SERENA_PROXY_LOG"] = logPath;

		var process = Process.Start(startInfo)
			?? throw new InvalidOperationException($"не удалось запустить прокси: {executable}");

		// http-режим дублирует лог в консоль: без чтения потоков прокси упрётся в буфер
		_ = Task.Run(async () => { try { await process.StandardOutput.ReadToEndAsync(); } catch (Exception) { } });
		_ = Task.Run(async () => { try { await process.StandardError.ReadToEndAsync(); } catch (Exception) { } });

		var session = new HttpProxySession(process, port, logPath);
		try
		{
			await session.WaitHealthAsync();
			return session;
		}
		catch
		{
			await session.DisposeAsync();
			throw;
		}
	}

	public static int NewId() => Interlocked.Increment(ref _nextId);

	public async Task<JsonObject> InitializeAsync()
	{
		var (response, body) = await PostAsync(null, new JsonObject
		{
			["jsonrpc"] = "2.0",
			["id"] = 1,
			["method"] = "initialize",
			["params"] = new JsonObject
			{
				["protocolVersion"] = "2025-06-18",
				["capabilities"] = new JsonObject { ["roots"] = new JsonObject { ["listChanged"] = true } },
				["clientInfo"] = new JsonObject { ["name"] = "serena-proxy-tests", ["version"] = "1.0" },
			},
		});

		try
		{
			Session = response.Headers.TryGetValues("Mcp-Session-Id", out var values)
				? values.FirstOrDefault()
				: null;
		}
		finally { response.Dispose(); }

		if (Session is null) { throw new InvalidOperationException("initialize не выдал Mcp-Session-Id"); }

		using var notification = await PostRawAsync(Session, new JsonObject
		{
			["jsonrpc"] = "2.0",
			["method"] = "notifications/initialized",
		});
		if ((int)notification.StatusCode != 202)
			throw new InvalidOperationException($"notifications/initialized вернул {(int)notification.StatusCode}");

		return body;
	}

	public Task<JsonObject> CallToolAsync(string name, JsonNode? arguments) =>
		PostJsonAsync(new JsonObject
		{
			["jsonrpc"] = "2.0",
			["id"] = NewId(),
			["method"] = "tools/call",
			["params"] = new JsonObject { ["name"] = name, ["arguments"] = arguments },
		});

	public async Task<JsonObject> ListToolsAsync(TimeSpan? timeout = null)
	{
		using var cancellation = new CancellationTokenSource(timeout ?? TimeSpan.FromMinutes(3));
		using var response = await PostRawAsync(Session, new JsonObject
		{
			["jsonrpc"] = "2.0",
			["id"] = NewId(),
			["method"] = "tools/list",
		}, cancellation.Token);
		var text = await response.Content.ReadAsStringAsync(cancellation.Token);
		return JsonNode.Parse(text)?.AsObject() ?? new JsonObject();
	}

	public async Task<(HttpResponseMessage Response, JsonObject Body)> PostAsync(string? session, JsonObject message)
	{
		var response = await PostRawAsync(session, message);
		var text = await response.Content.ReadAsStringAsync();
		return (response, JsonNode.Parse(text)?.AsObject() ?? new JsonObject());
	}

	public async Task<HttpResponseMessage> PostRawAsync(string? session, JsonObject message, CancellationToken token = default)
	{
		using var request = new HttpRequestMessage(HttpMethod.Post, "mcp")
		{
			Content = new StringContent(message.ToJsonString(), Encoding.UTF8, "application/json"),
		};
		request.Headers.Accept.ParseAdd("application/json, text/event-stream");
		if (session is not null) { request.Headers.Add("Mcp-Session-Id", session); }

		return await Client.SendAsync(request, token);
	}

	public string LogText
	{
		get
		{
			if (!File.Exists(_logPath)) { return string.Empty; }

			using var stream = new FileStream(_logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			using var reader = new StreamReader(stream, Encoding.UTF8);
			return reader.ReadToEnd();
		}
	}

	async Task<JsonObject> PostJsonAsync(JsonObject message)
	{
		var (response, body) = await PostAsync(Session, message);
		using (response)
		{
			if (!response.IsSuccessStatusCode)
				throw new InvalidOperationException($"HTTP {(int)response.StatusCode}: {body.ToJsonString()}");
		}

		return body;
	}

	async Task WaitHealthAsync()
	{
		var deadline = DateTime.UtcNow.AddSeconds(60);
		while (DateTime.UtcNow < deadline)
		{
			try
			{
				using var response = await Client.GetAsync("health");
				if (response.IsSuccessStatusCode)
				{
					var body = JsonNode.Parse(await response.Content.ReadAsStringAsync());
					if (body?["status"]?.GetValue<string>() == "ok") { return; }
				}
			}
			catch (HttpRequestException) { /* порт ещё не открыт */ }

			await Task.Delay(250);
		}

		throw new TimeoutException("прокси не открыл /health за 60 с");
	}

	public async ValueTask DisposeAsync()
	{
		try
		{
			if (!_process.HasExited) { _process.Kill(entireProcessTree: true); }
			_process.WaitForExit(10_000);
		}
		catch (Exception) { /* процесс уже ушёл */ }
		finally { _process.Dispose(); }

		Client.Dispose();

		try { File.Delete(_logPath); }
		catch (IOException) { }
		catch (UnauthorizedAccessException) { }
	}

	static int FreePort()
	{
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		listener.Stop();
		return port;
	}
}
