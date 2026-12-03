using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace SerenaProxy;

/// <summary>
/// Пул инстансов Serena: ключ — нормализованный путь, значение — клиент к уже поднятому (или поднимаемому)
/// серверу. Путь → инстанс, а не «сессия → путь»: так один и тот же инстанс переиспользуется всеми
/// вызовами и всеми клиентами (в http-режиме точка входа одна), а разные деревья не мешают друг другу.
/// Пул помнит, какие инстансы поднял он сам, чтобы на выходе погасить только свои.
/// </summary>
sealed class SerenaPool
{
	readonly object _lock = new();
	readonly Dictionary<string, SerenaClient> _clients = new();
	readonly Dictionary<string, Task<SerenaClient>> _pending = new();
	readonly Dictionary<string, string> _roots = new();     // ключ -> исходный путь (для stop на выходе)
	readonly HashSet<string> _started = new();              // ключи инстансов, поднятых прокси
	readonly string _repoRoot;
	readonly ILogger _log;

	public SerenaPool(string repoRoot, ILogger log)
	{
		_repoRoot = repoRoot;
		_log = log;
	}

	public static string Normalize(string path) =>
		Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToLowerInvariant();

	/// <summary>Готовность инстанса корня: уже в пуле, ещё поднимается или его не запрашивали.</summary>
	public enum Readiness
	{
		Absent,
		Starting,
		Ready,
	}

	public Readiness GetReadiness(string root)
	{
		var key = Normalize(root);

		lock (_lock)
		{
			if (_clients.ContainsKey(key)) { return Readiness.Ready; }
			if (_pending.ContainsKey(key)) { return Readiness.Starting; }
			return Readiness.Absent;
		}
	}

	public Task<SerenaClient> GetAsync(string root)
	{
		var key = Normalize(root);

		lock (_lock)
		{
			if (_clients.TryGetValue(key, out var existing)) { return Task.FromResult(existing); }
			if (_pending.TryGetValue(key, out var pending)) { return pending; }

			_roots[key] = root;
			var started = CreateAsync(root, key);
			_pending[key] = started;
			return started;
		}
	}

	// прогрев: поднимаем инстанс заранее, чтобы первый вызов не ждал холодный индекс
	public void WarmUp(string root)
	{
		_ = GetAsync(root).ContinueWith(
			finished =>
			{
				if (finished.IsFaulted)
				{
					_log.LogWarning("warm-up {Root}: не удалось — {Message}", root, finished.Exception?.GetBaseException().Message);
				}
				else
				{
					_log.LogInformation("warm-up {Root}: готов", root);
				}
			},
			TaskScheduler.Default);
	}

	// инстанс не отвечает (остановили, упал) - выбрасываем клиента, следующий вызов поднимет заново
	public void Evict(string root)
	{
		var key = Normalize(root);
		SerenaClient? evicted = null;

		lock (_lock)
		{
			if (_clients.Remove(key, out var client)) { evicted = client; }
		}

		evicted?.Dispose();
	}

	/// <summary>
	/// Гасим инстансы, которые прокси поднял сам (найденные живыми не трогаем: их поднял кто-то другой).
	/// Зовётся при штатном выходе; при жёстком убийстве процесса работает job object.
	/// </summary>
	public void StopOwnInstances()
	{
		List<string> roots;
		lock (_lock)
		{
			roots = _started.Where(key => _roots.ContainsKey(key)).Select(key => _roots[key]).ToList();
			_started.Clear();
		}

		if (roots.Count == 0) { return; }

		_log.LogInformation("гашу свои инстансы ({Count}): {Roots}", roots.Count, string.Join("; ", roots));
		foreach (var root in roots)
		{
			try { InstanceManager.Stop(root, _log); }
			catch (Exception exception) { _log.LogWarning("остановка {Root}: {Message}", root, exception.Message); }
		}
	}

	async Task<SerenaClient> CreateAsync(string root, string key)
	{
		try
		{
			var stopwatch = Stopwatch.StartNew();

			// подъём инстанса - блокирующий вызов (запускает сервер и ждёт готовности до 4 минут),
			// поэтому уводим его с вызывающего потока: иначе первый вызов виснет прямо в GetAsync и не доходит
			// до таймаута готовности, а на холодном старте это выглядит как «прокси завис»
			var instance = await Task.Run(() => InstanceManager.Ensure(root, _repoRoot, _log));

			var client = new SerenaClient(instance.Port, _log);
			await client.InitializeAsync();

			lock (_lock)
			{
				_clients[key] = client;
				_pending.Remove(key);
				if (instance.StartedByProxy) { _started.Add(key); }
			}

			_log.LogInformation("instance {Root}: port={Port}, за {ElapsedMilliseconds} мс", root, instance.Port, stopwatch.ElapsedMilliseconds);
			return client;
		}
		catch
		{
			lock (_lock) { _pending.Remove(key); }
			throw;
		}
	}
}
