using System.Diagnostics;
using System.Text.Json.Nodes;
using TUnit.Assertions;
using TUnit.Core;

namespace SerenaProxy.Tests;

/// <summary>
/// Самопроверка прокси вместо `selftest.ps1` (задача 22): быстрые проверки без инстанса Serena
/// (initialize, обязательный `root`, типы аргументов, `serena_health`, лог) и явные медленные
/// с живым инстансом (`tools/list` и кэш, вызовы, параллельность, отмена, чужой путь, холодный старт).
/// </summary>
[NotInParallel]
public sealed class SmokeTests
{
	[Test]
	public async Task Initialize_ReturnsProxyInfoAndRootInstruction()
	{
		await using var proxy = ProxySession.Start();
		var response = await proxy.InitializeAsync();

		await Assert.That(response["result"]?["serverInfo"]?["name"]?.GetValue<string>()).IsEqualTo("serena-proxy");
		await Assert.That(response["result"]?["instructions"]?.GetValue<string>() ?? string.Empty).Contains("root");
	}

	[Test]
	public async Task CallWithoutRoot_ReturnsActionableError()
	{
		await using var proxy = ProxySession.Start();
		await proxy.InitializeAsync();

		var response = await proxy.CallToolAsync("find_symbol", new JsonObject { ["name_path_pattern"] = "SerenaClient" });

		await Assert.That(IsError(response)).IsTrue();
		await Assert.That(AllText(response)).Contains("root обязателен");
	}

	[Test]
	public async Task ArgumentsNotObject_ReturnActionableError()
	{
		await using var proxy = ProxySession.Start();
		await proxy.InitializeAsync();

		foreach (var arguments in new JsonNode[] { new JsonArray(), JsonValue.Create("x")! })
		{
			var response = await proxy.CallToolAsync("find_symbol", arguments);

			await Assert.That(IsError(response)).IsTrue();
			await Assert.That(AllText(response)).Contains("не объектом");
		}
	}

	[Test]
	public async Task RootNotString_ReturnsActionableError()
	{
		await using var proxy = ProxySession.Start();
		await proxy.InitializeAsync();

		var response = await proxy.CallToolAsync("find_symbol", new JsonObject
		{
			["name_path_pattern"] = "SerenaClient",
			["root"] = 123,
		});

		await Assert.That(IsError(response)).IsTrue();
		await Assert.That(AllText(response)).Contains("root должен быть строкой");
		await Assert.That(response["error"] is null).IsTrue();
	}

	[Test]
	public async Task NameNotString_ReturnsActionableError()
	{
		await using var proxy = ProxySession.Start();
		await proxy.InitializeAsync();

		var id = proxy.NewId();
		await proxy.WriteRequestAsync(id, "tools/call", new JsonObject { ["name"] = 5, ["arguments"] = new JsonObject() });
		var response = await proxy.ReadResponseAsync(id);

		await Assert.That(IsError(response)).IsTrue();
		await Assert.That(AllText(response)).Contains("имя инструмента");
	}

	[Test]
	public async Task SerenaHealth_ReturnsProxyState()
	{
		await using var proxy = ProxySession.Start();
		await proxy.InitializeAsync();

		var response = await proxy.CallToolAsync("serena_health", new JsonObject { ["root"] = ProxySession.RepositoryRoot() });

		await Assert.That(IsError(response)).IsFalse();
		var health = JsonNode.Parse(AllText(response))!.AsObject();
		await Assert.That(health["proxy"] is not null).IsTrue();
		await Assert.That(health["state"]?.GetValue<string>() is not null).IsTrue();
	}

	[Test]
	public async Task Log_HasToolCallResultLines()
	{
		await using var proxy = ProxySession.Start();
		await proxy.InitializeAsync();

		await proxy.CallToolAsync("find_symbol", new JsonObject { ["name_path_pattern"] = "SerenaClient" });

		var log = proxy.LogText;
		await Assert.That(log).Contains("tools/call");
		await Assert.That(log).Contains("isError=");
	}

	/// <summary>
	/// Медленный кейс: инстанс поднят, прокси ходит в Serena. Список инструментов приходит из памяти,
	/// вызовы работают, параллельные не мешают друг другу, отменённый не отвечает, чужой путь даёт оговорку.
	/// </summary>
	[Test]
	[Explicit]
	[Category("Slow")]
	public async Task LiveInstance_ToolsListCallsParallelCancelAndForeignPath()
	{
		var root = ProxySession.ToolRoot();
		await using var proxy = ProxySession.Start(root);
		await proxy.InitializeAsync();
		await WaitLanguageReadyAsync(proxy, root);

		var firstList = await proxy.ListToolsAsync(TimeSpan.FromMinutes(3));
		var tools = firstList["result"]?["tools"]?.AsArray() ?? new JsonArray();

		await Assert.That(tools.Count >= 30).IsTrue();
		await Assert.That(tools.Any(tool => tool?["name"]?.GetValue<string>() == "get_diagnostics_for_file")).IsTrue();
		await Assert.That(tools.Any(tool => tool?["inputSchema"]?["properties"]?["root"] is not null)).IsTrue();

		var cachedWatch = Stopwatch.StartNew();
		var secondList = await proxy.ListToolsAsync(TimeSpan.FromSeconds(30));
		cachedWatch.Stop();

		await Assert.That(cachedWatch.Elapsed < TimeSpan.FromSeconds(10)).IsTrue();
		await Assert.That(secondList["result"]?["tools"]?.AsArray().Count ?? 0).IsEqualTo(tools.Count);

		var overview = await proxy.CallToolAsync("get_symbols_overview", new JsonObject
		{
			["root"] = root,
			["relative_path"] = "SerenaClient.cs",
		});
		await Assert.That(IsError(overview)).IsFalse();
		await Assert.That(AllText(overview)).Contains("SerenaClient");

		var find = await proxy.CallToolAsync("find_symbol", new JsonObject
		{
			["root"] = root,
			["name_path_pattern"] = "SerenaClient",
			["relative_path"] = "SerenaClient.cs",
		});
		await Assert.That(IsError(find)).IsFalse();
		await Assert.That(AllText(find)).Contains("SerenaClient");

		// параллельные вызовы: отправлены подряд, ответы приходят в любом порядке
		var findId = proxy.NewId();
		var overviewId = proxy.NewId();
		await proxy.WriteRequestAsync(findId, "tools/call", new JsonObject
		{
			["name"] = "find_symbol",
			["arguments"] = new JsonObject
			{
				["root"] = root,
				["name_path_pattern"] = "SerenaClient",
				["relative_path"] = "SerenaClient.cs",
			},
		});
		await proxy.WriteRequestAsync(overviewId, "tools/call", new JsonObject
		{
			["name"] = "get_symbols_overview",
			["arguments"] = new JsonObject
			{
				["root"] = root,
				["relative_path"] = "SerenaClient.cs",
			},
		});

		var parallelFind = await proxy.ReadResponseAsync(findId, TimeSpan.FromMinutes(2));
		var parallelOverview = await proxy.ReadResponseAsync(overviewId, TimeSpan.FromMinutes(2));
		await Assert.That(IsError(parallelFind)).IsFalse();
		await Assert.That(IsError(parallelOverview)).IsFalse();

		// отмена: вызов долгий, сразу за ним notifications/cancelled — ответа на него быть не должно
		var cancelId = proxy.NewId();
		await proxy.WriteRequestAsync(cancelId, "tools/call", new JsonObject
		{
			["name"] = "execute_shell_command",
			["arguments"] = new JsonObject
			{
				["root"] = root,
				["command"] = "Start-Sleep -Seconds 10",
				["timeout_seconds"] = 60,
			},
		});
		await Task.Delay(300);
		await proxy.WriteNotificationAsync("notifications/cancelled", new JsonObject
		{
			["requestId"] = cancelId,
			["reason"] = "smoke",
		});

		var pingId = proxy.NewId();
		await proxy.WriteRequestAsync(pingId, "ping", null);
		var ping = await proxy.ReadResponseAsync(pingId, TimeSpan.FromMinutes(2));
		await Assert.That(ping["result"] is not null).IsTrue();
		await Task.Delay(500);
		await Assert.That(proxy.HasResponse(cancelId)).IsFalse();

		// чужой путь в аргументе-пути: прокси дописывает оговорку в ответ
		var foreign = await proxy.CallToolAsync("read_file", new JsonObject
		{
			["root"] = root,
			["relative_path"] = @"D:\outside-root\AGENTS.md",
		});
		try { await ProxyCli.RunAsync("stop", root); }
		catch (Exception) { }
		await Assert.That(AllText(foreign)).Contains("другого дерева");
	}

	/// <summary>
	/// Холодный старт: инстанса для корня нет. Первый вызов обязан ответить быстро (не зависнуть), а если
	/// инстанс не успел — понятной ошибкой «ещё поднимается»; после подъёма вызов проходит. На маленьком
	/// решении инстанс поднимается за ~4 с, поэтому ошибка не гарантирована. Тест явный: ~1 ГБ памяти.
	/// </summary>
	[Test]
	[Explicit]
	[Category("Slow")]
	public async Task ColdStart_ReturnsActionableErrorThenSucceeds()
	{
		var root = ProxySession.ToolRoot();
		await ProxyCli.RunAsync("stop", root);

		await using var proxy = ProxySession.Start(root);
		try
		{
			await proxy.InitializeAsync();

			var call = new JsonObject
			{
				["root"] = root,
				["name_path_pattern"] = "SerenaClient",
				["relative_path"] = "SerenaClient.cs",
			};

			var watch = Stopwatch.StartNew();
			var first = await proxy.CallToolAsync("find_symbol", call);
			watch.Stop();

			await Assert.That(watch.Elapsed < TimeSpan.FromSeconds(20)).IsTrue();
			if (IsError(first))
			{
				await Assert.That(AllText(first)).Contains("поднимается");
			}

			var succeeded = !IsError(first);
			var deadline = DateTime.UtcNow.AddMinutes(4);
			while (!succeeded && DateTime.UtcNow < deadline)
			{
				await Task.Delay(TimeSpan.FromSeconds(10));
				var next = await proxy.CallToolAsync("find_symbol", call);
				if (!IsError(next)) { succeeded = true; break; }
			}

			await Assert.That(succeeded).IsTrue();
		}
		finally
		{
			try { await ProxyCli.RunAsync("stop", root); }
			catch (Exception) { /* прокси уже нет — инстанс всё равно погасится при следующем stop */ }
		}
	}

	static async Task WaitLanguageReadyAsync(ProxySession proxy, string root)
	{
		await proxy.CallToolAsync("warm_language_server", new JsonObject { ["root"] = root });

		var deadline = DateTime.UtcNow.AddMinutes(10);
		var state = string.Empty;
		while (DateTime.UtcNow < deadline)
		{
			var response = await proxy.CallToolAsync("get_language_server_status", new JsonObject { ["root"] = root });
			try
			{
				var status = JsonNode.Parse(AllText(response));
				state = status?["csharp"]?["state"]?.GetValue<string>()
					?? status?["state"]?.GetValue<string>()
					?? string.Empty;
			}
			catch (System.Text.Json.JsonException) { state = string.Empty; }

			if (state is "Ready" or "Partial") { return; }
			await Task.Delay(TimeSpan.FromSeconds(5));
		}

		throw new TimeoutException($"язык C# не готов за 10 минут (state={state})");
	}

	static bool IsError(JsonObject response) => response["result"]?["isError"]?.GetValue<bool>() ?? false;

	static string AllText(JsonObject response) => response["result"]?["content"] is JsonArray content
		? string.Join(" | ", content.Select(block => block?["text"]?.GetValue<string>() ?? string.Empty))
		: string.Empty;
}
