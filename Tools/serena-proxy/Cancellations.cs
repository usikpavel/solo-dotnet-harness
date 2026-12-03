using System.Text.Json.Nodes;

namespace SerenaProxy;

/// <summary>
/// Реестр идущих вызовов для отмены: клиент присылает notifications/cancelled с id запроса, и мы
/// отменяем соответствующий CancellationToken (он уходит в HttpClient, то есть поиск в Serena
/// действительно прекращается). Ключ включает сессию: в http-режиме id запросов у разных клиентов
/// совпадают (каждый начинает с 0), а отменять надо только свой вызов.
/// </summary>
sealed class Cancellations
{
	readonly object _lock = new();
	readonly Dictionary<string, CancellationTokenSource> _running = new();

	public CancellationTokenSource Start(string sessionId, JsonNode? id)
	{
		var tokenSource = new CancellationTokenSource();
		lock (_lock) { _running[Key(sessionId, id)] = tokenSource; }
		return tokenSource;
	}

	public void Finish(string sessionId, JsonNode? id)
	{
		lock (_lock) { _running.Remove(Key(sessionId, id)); }
	}

	// false - такого вызова уже нет (успел завершиться или id чужой)
	public bool Cancel(string sessionId, JsonNode? requestId)
	{
		CancellationTokenSource? tokenSource;
		lock (_lock) { _running.TryGetValue(Key(sessionId, requestId), out tokenSource); }
		if (tokenSource is null) { return false; }

		tokenSource.Cancel();
		return true;
	}

	static string Key(string sessionId, JsonNode? id) => $"{sessionId}|{id?.ToJsonString()}";
}
