using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace SerenaProxy;

/// <summary>
/// MCP-клиент к инстансу Serena по streamable HTTP: initialize, tools/list, tools/call.
/// Ответ приходит либо как application/json, либо как SSE (event: message + data: {...}); SSE читаем
/// построчно и останавливаемся на сообщении со своим id - так не зависим от того, как сервер закроет поток.
/// Токен отмены идёт от клиента прокси (notifications/cancelled) и передаётся в HttpClient - задача 151.6.
/// </summary>
sealed class SerenaClient : IDisposable
{
	const int MaxAttempts = 3;

	readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(30) };
	readonly ILogger _log;
	readonly string _endpoint;
	string? _sessionId;
	int _nextId;

	public SerenaClient(int port, ILogger log)
	{
		_endpoint = $"http://127.0.0.1:{port}/mcp";
		_log = log;
	}

	public void Dispose() => _http.Dispose();

	// initialize идёт при подъёме инстанса и общий для всех вызовов: отмена конкретного вызова его не касается
	public async Task InitializeAsync()
	{
		var result = await SendAsync(new JsonObject
		{
			["jsonrpc"] = "2.0",
			["id"] = NextId(),
			["method"] = "initialize",
			["params"] = new JsonObject
			{
				["protocolVersion"] = "2025-06-18",
				["capabilities"] = new JsonObject(),
				["clientInfo"] = new JsonObject { ["name"] = "serena-proxy", ["version"] = "1.0" },
			},
		}, CancellationToken.None);

		_log.LogInformation("serena initialize ok, serverInfo={ServerInfo} session={SessionId}", result?["serverInfo"]?.ToJsonString(), _sessionId);

		await SendNotificationAsync(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" });
	}

	public async Task<JsonNode?> ListToolsAsync(CancellationToken token)
	{
		var result = await SendAsync(new JsonObject
		{
			["jsonrpc"] = "2.0",
			["id"] = NextId(),
			["method"] = "tools/list",
			["params"] = new JsonObject(),
		}, token);

		return result?["tools"];
	}

	// аргументы клонируем: узел, однажды вставленный в запрос, уже имеет родителя, и повторная попытка
	// (переподключение в WithReconnect) на том же узле падает с «The node already has a parent»
	public async Task<JsonNode?> CallToolAsync(string name, JsonNode? arguments, CancellationToken token)
	{
		return await SendAsync(new JsonObject
		{
			["jsonrpc"] = "2.0",
			["id"] = NextId(),
			["method"] = "tools/call",
			["params"] = new JsonObject
			{
				["name"] = name,
				["arguments"] = arguments?.DeepClone() ?? new JsonObject(),
			},
		}, token);
	}

	// вызовы идут параллельно, поэтому id берём атомарно: повтор id означал бы «ответ не тому вызову»
	int NextId() => Interlocked.Increment(ref _nextId);

	// обрыв соединения и таймаут - транзиентные: повторяем, иначе агент видит ошибку на ровном месте.
	// Попыток немного: если инстанс умер, быстрее среагировать переподключением (см. SerenaPool.Evict),
	// а не ждать повторов - у клиента свой таймаут на вызов. Отменённый вызов не повторяем.
	async Task<JsonNode?> SendAsync(JsonObject request, CancellationToken token)
	{
		for (var attempt = 1; ; attempt++)
		{
			try
			{
				return await SendOnceAsync(request, token);
			}
			catch (Exception exception) when (attempt < MaxAttempts && !token.IsCancellationRequested && IsTransient(exception))
			{
				_log.LogWarning("попытка {Attempt} не удалась ({Message}), повторяю", attempt, exception.Message);
				await Task.Delay(200 * attempt, token);
			}
		}
	}


	static bool IsTransient(Exception exception) =>
		exception is HttpRequestException or IOException or TaskCanceledException;

	async Task<JsonNode?> SendOnceAsync(JsonObject request, CancellationToken token)
	{
		var id = request["id"]?.GetValue<int>() ?? 0;
		using var message = CreateRequest(request.ToJsonString());

		using var response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token);

		if (_sessionId is null && response.Headers.TryGetValues("mcp-session-id", out var values))
		{
			_sessionId = values.FirstOrDefault();
		}

		var mediaType = response.Content.Headers.ContentType?.MediaType;
		var isEventStream = mediaType?.Contains("event-stream", StringComparison.OrdinalIgnoreCase) == true;

		if (!response.IsSuccessStatusCode)
		{
			var errorBody = isEventStream
				? await ReadEventStreamAsync(response, id, token)
				: await response.Content.ReadAsStringAsync(token);

			// инстанс перезапустили (например, `serena-proxy restart` из CLI): наша сессия для него чужая.
			// Это не ошибка вызова, а повод переподключиться - см. WithReconnect в Program.cs
			if (IsSessionLost(errorBody)) { throw new SessionLostException($"сессия Serena не найдена: {Trim(errorBody)}"); }

			throw new SerenaException($"Serena ответила HTTP {(int)response.StatusCode}: {Trim(errorBody)}");
		}

		var payload = isEventStream
			? await ReadEventStreamAsync(response, id, token)
			: await response.Content.ReadAsStringAsync(token);

		if (string.IsNullOrWhiteSpace(payload)) { throw new SerenaException("Serena вернула пустой ответ"); }

		var node = JsonNode.Parse(payload);
		if (node?["error"] is { } error)
		{
			if (IsSessionLost(error.ToJsonString())) { throw new SessionLostException($"сессия Serena не найдена: {Trim(payload)}"); }

			throw new SerenaException($"Serena вернула ошибку: {error.ToJsonString()}");
		}

		return node?["result"];
	}

	async Task SendNotificationAsync(JsonObject notification)
	{
		using var message = CreateRequest(notification.ToJsonString());
		using var response = await _http.SendAsync(message);

		if (!response.IsSuccessStatusCode)
		{
			throw new SerenaException($"Serena ответила HTTP {(int)response.StatusCode} на {notification["method"]}");
		}
	}

	HttpRequestMessage CreateRequest(string json)
	{
		var message = new HttpRequestMessage(HttpMethod.Post, _endpoint)
		{
			Content = new StringContent(json, Encoding.UTF8, "application/json"),
		};
		message.Headers.Accept.ParseAdd("application/json, text/event-stream");
		if (_sessionId is not null) { message.Headers.TryAddWithoutValidation("mcp-session-id", _sessionId); }

		return message;
	}

	// читаем SSE до сообщения с нужным id; если поток закрылся раньше - возвращаем последнее, что видели
	async Task<string> ReadEventStreamAsync(HttpResponseMessage response, int id, CancellationToken token)
	{
		await using var stream = await response.Content.ReadAsStreamAsync(token);
		using var reader = new StreamReader(stream, Encoding.UTF8);

		var fallback = string.Empty;
		while (await reader.ReadLineAsync(token) is { } line)
		{
			if (!line.StartsWith("data:", StringComparison.Ordinal)) { continue; }

			var data = line[5..].Trim();
			if (data.Length == 0) { continue; }

			fallback = data;
			if (JsonNode.Parse(data)?["id"]?.GetValue<int>() == id) { return data; }
		}

		return fallback;
	}

	static string Trim(string value) => value.Length <= 400 ? value : value[..400] + "…";

	// так отвечает Serena (FastMCP), когда инстанс перезапустили, а клиент пришёл со старым Mcp-Session-Id
	static bool IsSessionLost(string body) =>
		body.Contains("Session not found", StringComparison.OrdinalIgnoreCase)
		|| body.Contains("Missing session ID", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Сессия MCP у инстанса больше не живёт: инстанс перезапустили (например, `serena-proxy restart` из CLI).
/// Наследник <see cref="SerenaException"/> - если переподключиться не удастся, ошибка всё равно дойдёт до агента.
/// </summary>
sealed class SessionLostException : SerenaException
{
	public SessionLostException(string message) : base(message) { }
}
