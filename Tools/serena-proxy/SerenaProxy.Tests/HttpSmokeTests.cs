using System.Diagnostics;
using System.Text.Json.Nodes;
using TUnit.Assertions;
using TUnit.Core;

namespace SerenaProxy.Tests;

/// <summary>
/// HTTP-режим прокси вместо `selftest-http.ps1` (задача 22): быстрые проверки `initialize`/сессии/
/// уведомления и ошибок аргументов без инстанса; явный медленный — `tools/list` и кэш, `tools/call`,
/// отмена через `notifications/cancelled` с ответом 202 без результата.
/// </summary>
[NotInParallel]
public sealed class HttpSmokeTests
{
	[Test]
	public async Task Initialize_ReturnsSessionAndInstructions()
	{
		await using var proxy = await HttpProxySession.StartAsync(ProxySession.RepositoryRoot());
		var response = await proxy.InitializeAsync();

		await Assert.That(proxy.Session is not null).IsTrue();
		await Assert.That(response["result"]?["serverInfo"]?["name"]?.GetValue<string>()).IsEqualTo("serena-proxy");
		await Assert.That(response["result"]?["instructions"]?.GetValue<string>() ?? string.Empty).Contains("root");
	}

	[Test]
	public async Task Notification_ReturnsAccepted()
	{
		await using var proxy = await HttpProxySession.StartAsync(ProxySession.RepositoryRoot());
		await proxy.InitializeAsync();

		using var response = await proxy.PostRawAsync(proxy.Session, new JsonObject
		{
			["jsonrpc"] = "2.0",
			["method"] = "notifications/initialized",
		});

		await Assert.That((int)response.StatusCode).IsEqualTo(202);
	}

	[Test]
	public async Task CallWithoutRoot_ReturnsActionableError()
	{
		await using var proxy = await HttpProxySession.StartAsync(ProxySession.RepositoryRoot());
		await proxy.InitializeAsync();

		var response = await proxy.CallToolAsync("find_symbol", new JsonObject { ["name_path_pattern"] = "SerenaClient" });

		await Assert.That(IsError(response)).IsTrue();
		await Assert.That(AllText(response)).Contains("root обязателен");
	}

	[Test]
	public async Task ArgumentsNotObject_ReturnsActionableError()
	{
		await using var proxy = await HttpProxySession.StartAsync(ProxySession.RepositoryRoot());
		await proxy.InitializeAsync();

		var response = await proxy.CallToolAsync("find_symbol", new JsonArray());

		await Assert.That(IsError(response)).IsTrue();
		await Assert.That(AllText(response)).Contains("не объектом");
	}

	[Test]
	public async Task RootNotString_ReturnsActionableError()
	{
		await using var proxy = await HttpProxySession.StartAsync(ProxySession.RepositoryRoot());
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

	/// <summary>
	/// Медленный кейс: инстанс поднят, HTTP-режим ходит в Serena. Список инструментов приходит с `root`
	/// в схемах и второй раз — из памяти; `tools/call` работает; отменённый вызов отвечает 202 без результата.
	/// Корень — `Tools/serena-proxy`: у него своё решение, и `SerenaClient.cs` в scope.
	/// </summary>
	[Test]
	[Explicit]
	[Category("Slow")]
	public async Task LiveInstance_ToolsListToolCallAndCancellation()
	{
		var root = ProxySession.ToolRoot();
		await using var proxy = await HttpProxySession.StartAsync(root);
		try
		{
			await proxy.InitializeAsync();

			var first = await proxy.ListToolsAsync(TimeSpan.FromMinutes(3));
			var tools = first["result"]?["tools"]?.AsArray() ?? new JsonArray();
			await Assert.That(tools.Count >= 30).IsTrue();
			await Assert.That(tools.Any(tool => tool?["name"]?.GetValue<string>() == "get_diagnostics_for_file")).IsTrue();
			await Assert.That(tools.Any(tool => tool?["inputSchema"]?["properties"]?["root"] is not null)).IsTrue();

			var cachedWatch = Stopwatch.StartNew();
			var second = await proxy.ListToolsAsync(TimeSpan.FromSeconds(30));
			cachedWatch.Stop();
			await Assert.That(cachedWatch.Elapsed < TimeSpan.FromSeconds(10)).IsTrue();
			await Assert.That(second["result"]?["tools"]?.AsArray().Count ?? 0).IsEqualTo(tools.Count);

			var read = await proxy.CallToolAsync("read_file", new JsonObject
			{
				["root"] = root,
				["relative_path"] = "SerenaClient.cs",
			});
			await Assert.That(IsError(read)).IsFalse();
			await Assert.That(AllText(read)).Contains("SerenaClient");

			// отмена: долгий вызов уходит отдельным POST, не дожидаясь ответа; ждём по логу, что прокси
			// принял запрос, и только потом шлём notifications/cancelled
			var cancelId = HttpProxySession.NewId();
			var longCall = proxy.PostRawAsync(proxy.Session, new JsonObject
			{
				["jsonrpc"] = "2.0",
				["id"] = cancelId,
				["method"] = "tools/call",
				["params"] = new JsonObject
				{
					["name"] = "execute_shell_command",
					["arguments"] = new JsonObject
					{
						["root"] = root,
						["command"] = "Start-Sleep -Seconds 10",
						["timeout_seconds"] = 60,
					},
				},
			});

			var marker = $"\"id\":{cancelId}";
			var deadline = DateTime.UtcNow.AddSeconds(15);
			while (DateTime.UtcNow < deadline && !proxy.LogText.Contains(marker))
				await Task.Delay(50);
			await Assert.That(proxy.LogText.Contains(marker)).IsTrue();
			await Task.Delay(150);

			using (var cancel = await proxy.PostRawAsync(proxy.Session, new JsonObject
			{
				["jsonrpc"] = "2.0",
				["method"] = "notifications/cancelled",
				["params"] = new JsonObject { ["requestId"] = cancelId, ["reason"] = "http-smoke" },
			}))
			{
				await Assert.That((int)cancel.StatusCode).IsEqualTo(202);
			}

			using var cancelled = await longCall;
			var cancelledText = await cancelled.Content.ReadAsStringAsync();
			await Assert.That((int)cancelled.StatusCode).IsEqualTo(202);
			await Assert.That(cancelledText).Contains("cancelled");
		}
		finally
		{
			try { await ProxyCli.RunAsync("stop", root); }
			catch (Exception) { /* прокси уже нет — инстанс погасит следующий stop */ }
		}
	}

	static bool IsError(JsonObject response) => response["result"]?["isError"]?.GetValue<bool>() ?? false;

	static string AllText(JsonObject response) => response["result"]?["content"] is JsonArray content
		? string.Join(" | ", content.Select(block => block?["text"]?.GetValue<string>() ?? string.Empty))
		: string.Empty;
}
