using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using SerenaProxy.Logging;

namespace SerenaProxy;

/// <summary>
/// HTTP-транспорт (streamable HTTP): прокси поднимается один раз (задача VS Code) и обслуживает всех
/// агентов — в отличие от stdio, где каждый клиент запускает свою копию прокси со своим пулом.
/// Сессия (Mcp-Session-Id) нужна только как пространство имён для id запросов: пул инстансов Serena
/// общий. Запросов к клиенту (roots/list) здесь нет: корень по умолчанию задаёт запускающий прокси,
/// а конкретный вызов уточняется аргументом root.
/// </summary>
sealed class HttpTransport
{
	public delegate Task<JsonObject?> RouteRequest(string sessionId, string method, JsonNode? id, JsonNode? message, CancellationToken token);
	public delegate void RouteNotification(string sessionId, string method, JsonNode? message);

	readonly int _port;
	readonly string _version;
	readonly ILogger _log;
	readonly ILogger _accessLog;
	readonly Cancellations _cancellations;
	readonly RouteRequest _route;
	readonly RouteNotification _notification;

	readonly object _stateLock = new();
	readonly DateTimeOffset _startedAt = DateTimeOffset.UtcNow;
	int _sessions;
	volatile bool _clientConnected;
	DateTimeOffset? _lastInitialize;
	string? _lastMethod;
	DateTimeOffset? _lastRequestAt;

	public HttpTransport(int port, string version, ILogger log, ILoggerFactory loggerFactory, Cancellations cancellations, RouteRequest route, RouteNotification notification)
	{
		_port = port;
		_version = version;
		_log = log;
		_accessLog = loggerFactory.CreateLogger(ProxyLogFactory.AccessCategory);
		_cancellations = cancellations;
		_route = route;
		_notification = notification;
	}

	/// <summary>Порт уже слушает: можно проверять, пришёл ли клиент после старта (self-nudge, задача 214.6).</summary>
	public event Action? Listening;

	/// <summary>Клиент присылал initialize: гонка старта выиграна, переподключать не нужно.</summary>
	public bool ClientInitialized => _clientConnected;

	public async Task RunAsync()
	{
		using var listener = new HttpListener();
		listener.Prefixes.Add($"http://localhost:{_port}/");
		listener.Prefixes.Add($"http://127.0.0.1:{_port}/");

		// Клиент держит соединение без запросов и пингует раз в минуту. Системный idle-таймаут HTTP.sys
		// (120 с) после сна или долгой паузы может сработать раньше пинга, а такой «разрыв» Comate
		// переживает так же плохо, как проигранную гонку старта. Максимум здесь 65535 с — «∞» не
		// принимается, 10 минут с запасом перекрывают интервал пинга (задача 214).
		listener.TimeoutManager.IdleConnection = TimeSpan.FromMinutes(10);

		try
		{
			listener.Start();
		}
		catch (HttpListenerException exception)
		{
			_log.LogWarning("порт {_port} не открылся ({Message}): закройте другое окно или задайте --port", _port, exception.Message);
			return;
		}

		_log.LogInformation("http: слушаю http://localhost:{_port}/mcp (диагностика: http://localhost:{_port}/health)", _port, _port);
		_log.LogInformation("http: готов принимать агентов (Comate, Continue, SourceCraft)");
		Listening?.Invoke();

		while (true)
		{
			var context = await listener.GetContextAsync();
			_ = Task.Run(() => HandleAsync(context));
		}
	}

	async Task HandleAsync(HttpListenerContext context)
	{
		var request = context.Request;
		var remote = request.RemoteEndPoint?.ToString() ?? "unknown";

		try
		{
			// /health — состояние прокси без обращения к Serena: видно, жив ли порт и пришёл ли клиент
			// (задача 214). Остальные GET — по-прежнему SSE-канал, которого у прокси нет.
			if (request.HttpMethod == "GET" && request.Url?.AbsolutePath == "/health")
			{
				await WriteHealthAsync(context, remote);
				return;
			}

			if (request.HttpMethod == "GET")
			{
				// GET - это SSE-канал сервер->клиент; таких сообщений у прокси нет, канал не предлагаем
				await WriteTextAsync(context, remote, 405, "GET /mcp не поддерживается: прокси не шлёт запросы клиенту");
				return;
			}

			if (request.HttpMethod == "DELETE")
			{
				await WriteTextAsync(context, remote, 200, "сессия закрыта");
				return;
			}

			if (request.HttpMethod != "POST" || request.Url?.AbsolutePath != "/mcp")
			{
				await WriteTextAsync(context, remote, 404, "not found");
				return;
			}

			string body;
			using (var reader = new StreamReader(request.InputStream, Encoding.UTF8)) { body = await reader.ReadToEndAsync(); }
			if (string.IsNullOrWhiteSpace(body)) { await WriteTextAsync(context, remote, 400, "пустое тело запроса"); return; }

			JsonNode? message;
			try { message = JsonNode.Parse(body); }
			catch (JsonException) { await WriteTextAsync(context, remote, 400, "не JSON"); return; }

			if (message is not JsonObject json) { await WriteTextAsync(context, remote, 400, "пакетная отправка не поддерживается"); return; }

			var method = json["method"]?.GetValue<string>();
			var id = json["id"];
			var sessionId = request.Headers["Mcp-Session-Id"] ?? string.Empty;

			if (method is null)
			{
				// ответ клиента на запрос сервера: таких мы не шлём
				_log.LogInformation("<- (ответ клиента) {Body}", body);
				await WriteTextAsync(context, remote, 202, "accepted");
				return;
			}

			// на initialize выдаём идентификатор сессии: клиент шлёт его дальше в заголовке,
			// и id запросов разных клиентов не путаются между собой
			var newSession = method == "initialize" && sessionId.Length == 0;
			if (newSession) { sessionId = Guid.NewGuid().ToString("N"); }

			if (method == "initialize") { MarkInitialized(); }
			if (!method.StartsWith("notifications/", StringComparison.Ordinal)) { MarkRequest(method); }

			_log.LogInformation("<- [{SessionId}] {Method} {Body}", Session(sessionId), method, body);

			if (method.StartsWith("notifications/", StringComparison.Ordinal))
			{
				_notification(sessionId, method, json);
				await WriteTextAsync(context, remote, 202, "accepted");
				return;
			}

			var tokenSource = _cancellations.Start(sessionId, id);
			try
			{
				var response = await _route(sessionId, method, id, json, tokenSource.Token);
				if (response is null) { await WriteTextAsync(context, remote, 202, "cancelled"); return; }

				await WriteJsonAsync(context, remote, response, newSession ? sessionId : null);
			}
			finally { _cancellations.Finish(sessionId, id); }
		}
		catch (Exception exception)
		{
			_log.LogWarning("http: {Message}", exception.Message);
			try { await WriteTextAsync(context, remote, 500, exception.Message); }
			catch (Exception) { /* ответ мог уже уйти - клиент отвалился */ }
		}
	}

	// клиент пришёл: initialize был; счётчик сессий — сколько раз клиент подключался с начала старта прокси
	void MarkInitialized()
	{
		lock (_stateLock)
		{
			_sessions++;
			_clientConnected = true;
			_lastInitialize = DateTimeOffset.UtcNow;
		}
	}

	void MarkRequest(string method)
	{
		lock (_stateLock)
		{
			_lastMethod = method;
			_lastRequestAt = DateTimeOffset.UtcNow;
		}
	}

	/// <summary>Состояние прокси: жив ли порт, пришёл ли клиент, какие инстансы Serena подняты.</summary>
	async Task WriteHealthAsync(HttpListenerContext context, string remote)
	{
		bool connected;
		int sessions;
		DateTimeOffset? lastInitialize;
		string? lastMethod;
		DateTimeOffset? lastRequestAt;

		lock (_stateLock)
		{
			connected = _clientConnected;
			sessions = _sessions;
			lastInitialize = _lastInitialize;
			lastMethod = _lastMethod;
			lastRequestAt = _lastRequestAt;
		}

		var instances = new JsonArray();
		try
		{
			foreach (var instance in InstanceManager.Scan(_log))
			{
				instances.Add(new JsonObject
				{
					["port"] = instance.Port,
					["pid"] = instance.Pid,
					["root"] = instance.Root,
					["memoryMB"] = instance.MemoryMB,
					["listens"] = instance.Listens,
				});
			}
		}
		catch (Exception exception)
		{
			_log.LogWarning("health: список инстансов не получен ({Message})", exception.Message);
		}

		var payload = new JsonObject
		{
			["status"] = "ok",
			["pid"] = Environment.ProcessId,
			["startedAt"] = _startedAt.ToString("O"),
			["uptimeSeconds"] = Math.Round((DateTimeOffset.UtcNow - _startedAt).TotalSeconds, 1),
			["version"] = _version,
			["client"] = new JsonObject
			{
				["connected"] = connected,
				["sessions"] = sessions,
				["lastInitialize"] = lastInitialize?.ToString("O"),
			},
			["lastRequest"] = lastMethod is null
				? null
				: new JsonObject { ["method"] = lastMethod, ["at"] = lastRequestAt?.ToString("O") },
			["instances"] = instances,
		};

		await WriteJsonAsync(context, remote, payload, null);
	}

	/// <summary>Причина статуса для строки доступа — как в логах uvicorn.</summary>
	static string Reason(int status) => status switch
	{
		200 => "OK",
		202 => "Accepted",
		400 => "Bad Request",
		404 => "Not Found",
		405 => "Method Not Allowed",
		500 => "Internal Server Error",
		_ => string.Empty,
	};

	// подпись сессии в логе: одна и та же у строк запроса и у строк результата (задача 180.3)
	internal static string Session(string sessionId) => sessionId.Length == 0 ? "без сессии" : sessionId[..8];

	async Task WriteJsonAsync(HttpListenerContext context, string remote, JsonObject payload, string? sessionId)
	{
		var bytes = Encoding.UTF8.GetBytes(payload.ToJsonString());
		var response = context.Response;
		response.StatusCode = 200;
		response.ContentType = "application/json";
		response.ContentLength64 = bytes.Length;
		if (sessionId is not null) { response.Headers["Mcp-Session-Id"] = sessionId; }

		await response.OutputStream.WriteAsync(bytes);
		response.Close();

		_accessLog.LogInformation("{Remote} - \"{Method} {Path} HTTP/1.1\" {Status} {Reason}", remote, context.Request.HttpMethod, context.Request.Url?.AbsolutePath ?? "/", 200, Reason(200));
	}

	async Task WriteTextAsync(HttpListenerContext context, string remote, int statusCode, string text)
	{
		var bytes = Encoding.UTF8.GetBytes(text);
		var response = context.Response;
		response.StatusCode = statusCode;
		response.ContentType = "text/plain; charset=utf-8";
		response.ContentLength64 = bytes.Length;

		await response.OutputStream.WriteAsync(bytes);
		response.Close();

		_accessLog.LogInformation("{Remote} - \"{Method} {Path} HTTP/1.1\" {Status} {Reason}", remote, context.Request.HttpMethod, context.Request.Url?.AbsolutePath ?? "/", statusCode, Reason(statusCode));
	}
}
