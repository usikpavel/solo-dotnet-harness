using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using TUnit.Assertions;
using TUnit.Core;

namespace SerenaProxy.Tests;

/// <summary>
/// Задача 152.1: после CLI-`restart` инстанса прокси обязан переподключиться, а не отдавать клиенту
/// «Session not found». Сценарий: HTTP-прокси на свободном порту, `initialize` и сессия, вызов до
/// `restart`, `restart` того же корня, три вызова после — ни один не должен принести `Session not found`,
/// хотя бы один обязан вернуть осмысленный ответ; в логе прокси видно переподключение.
/// </summary>
[NotInParallel]
public sealed class SessionRestartTests
{
	[Test]
	[Explicit]
	[Category("Slow")]
	public async Task ProxyReconnectsAfterCliRestart()
	{
		var root = ProxySession.RepositoryRoot();
		var port = FreePort();
		var logPath = Path.Combine(Path.GetTempPath(), $"serena-proxy-session-{Guid.NewGuid():N}.log");
		var proxy = StartProxy(port, root, logPath);
		using var http = new HttpClient
		{
			BaseAddress = new Uri($"http://127.0.0.1:{port}/"),
			Timeout = TimeSpan.FromSeconds(120),
		};

		try
		{
			await WaitListeningAsync(http);

			var (initResponse, initBody) = await PostAsync(http, null, new JsonObject
			{
				["jsonrpc"] = "2.0",
				["id"] = 1,
				["method"] = "initialize",
				["params"] = new JsonObject
				{
					["protocolVersion"] = "2025-06-18",
					["capabilities"] = new JsonObject(),
					["clientInfo"] = new JsonObject { ["name"] = "serena-proxy-tests", ["version"] = "1.0" },
				},
			});

			await Assert.That(initResponse.IsSuccessStatusCode).IsTrue();
			await Assert.That(initBody["result"]?["serverInfo"]?["name"]?.GetValue<string>()).IsEqualTo("serena-proxy");

			var session = initResponse.Headers.TryGetValues("Mcp-Session-Id", out var values)
				? values.FirstOrDefault()
				: null;
			await Assert.That(session is not null).IsTrue();

			using (var notification = await PostRawAsync(http, session, new JsonObject
			{
				["jsonrpc"] = "2.0",
				["method"] = "notifications/initialized",
			}))
			{
				await Assert.That((int)notification.StatusCode).IsEqualTo(202);
			}

			var before = await CallOverviewAsync(http, session!, root, id: 2);
			await Assert.That(before.IsError).IsFalse();
			await Assert.That(before.Text.Contains("Session not found", StringComparison.OrdinalIgnoreCase)).IsFalse();

			var restart = await ProxyCli.RunAsync("restart", root);
			await Assert.That(restart.ExitCode).IsEqualTo(0);

			// первый вызов после restart может попасть в момент, когда инстанс ещё поднимается:
			// «Session not found» недопустим в любом из трёх ответов, осмысленный ответ — хотя бы в одном
			var succeeded = false;
			for (var index = 0; index < 3; index++)
			{
				var after = await CallOverviewAsync(http, session!, root, id: 10 + index);
				await Assert.That(after.Text.Contains("Session not found", StringComparison.OrdinalIgnoreCase)).IsFalse();
				await Assert.That(after.RpcError).IsNull();
				succeeded |= !after.IsError && after.Text.Length > 0;

				if (!succeeded) { await Task.Delay(1000); }
			}

			await Assert.That(succeeded).IsTrue();

			var log = ReadLog(logPath);
			await Assert.That(log.Contains("переподключаюсь", StringComparison.Ordinal)).IsTrue();
		}
		finally
		{
			StopProxy(proxy);

			// инстанс перезапускал CLI: после проверки гасим его, чтобы не держать память
			try { await ProxyCli.RunAsync("stop", root); }
			catch (Exception) { /* прокси уже нет — инстанс всё равно погасим при следующем stop */ }

			try { File.Delete(logPath); }
			catch (IOException) { }
			catch (UnauthorizedAccessException) { }
		}
	}

	// прокси пишет лог и держит файл открытым: читаем с FileShare.ReadWrite, как ProxySession.LogText
	static string ReadLog(string path)
	{
		using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		using var reader = new StreamReader(stream, Encoding.UTF8);
		return reader.ReadToEnd();
	}

	static async Task<CallResult> CallOverviewAsync(HttpClient http, string session, string root, int id)
	{
		var (response, body) = await PostAsync(http, session, new JsonObject
		{
			["jsonrpc"] = "2.0",
			["id"] = id,
			["method"] = "tools/call",
			["params"] = new JsonObject
			{
				["name"] = "get_symbols_overview",
				["arguments"] = new JsonObject
				{
					["root"] = root,
					["relative_path"] = "Tools/serena-proxy/SerenaClient.cs",
				},
			},
		});

		await Assert.That(response.IsSuccessStatusCode).IsTrue();

		var result = body["result"];
		var text = result?["content"]?.AsArray().FirstOrDefault()?["text"]?.GetValue<string>() ?? string.Empty;

		return new CallResult(result?["isError"]?.GetValue<bool>() ?? true, text, body["error"]);
	}

	static async Task<(HttpResponseMessage Response, JsonObject Body)> PostAsync(
		HttpClient http, string? session, JsonObject message)
	{
		var response = await PostRawAsync(http, session, message);
		var text = await response.Content.ReadAsStringAsync();
		var body = JsonNode.Parse(text)?.AsObject() ?? new JsonObject();
		return (response, body);
	}

	static async Task<HttpResponseMessage> PostRawAsync(HttpClient http, string? session, JsonObject message)
	{
		using var request = new HttpRequestMessage(HttpMethod.Post, "mcp")
		{
			Content = new StringContent(message.ToJsonString(), Encoding.UTF8, "application/json"),
		};
		request.Headers.Accept.ParseAdd("application/json, text/event-stream");
		if (session is not null) { request.Headers.Add("Mcp-Session-Id", session); }

		return await http.SendAsync(request);
	}

	static async Task WaitListeningAsync(HttpClient http)
	{
		var deadline = DateTime.UtcNow.AddSeconds(60);
		while (DateTime.UtcNow < deadline)
		{
			try
			{
				using var response = await http.GetAsync("health");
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

	static Process StartProxy(int port, string root, string logPath)
	{
		var executable = ProxySession.ProxyExecutable();
		var startInfo = new ProcessStartInfo(executable)
		{
			WorkingDirectory = Path.GetDirectoryName(executable)!,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
		};
		foreach (var argument in new[] { "--transport", "http", "--port", port.ToString(), "--root", root, "--self-nudge", "off" })
			startInfo.ArgumentList.Add(argument);
		startInfo.Environment["SERENA_PROXY_LOG"] = logPath;

		var process = Process.Start(startInfo)
			?? throw new InvalidOperationException($"не удалось запустить прокси: {executable}");

		// http-режим дублирует лог в консоль: без чтения потоков прокси упрётся в буфер
		_ = Task.Run(async () => { try { await process.StandardOutput.ReadToEndAsync(); } catch (Exception) { } });
		_ = Task.Run(async () => { try { await process.StandardError.ReadToEndAsync(); } catch (Exception) { } });

		return process;
	}

	static void StopProxy(Process process)
	{
		try
		{
			if (!process.HasExited) { process.Kill(entireProcessTree: true); }
			process.WaitForExit(10_000);
		}
		catch (Exception) { /* процесс уже ушёл */ }
		finally { process.Dispose(); }
	}

	static int FreePort()
	{
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		listener.Stop();
		return port;
	}

	readonly record struct CallResult(bool IsError, string Text, JsonNode? RpcError);
}
