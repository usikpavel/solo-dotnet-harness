using System.Text.Json.Nodes;
using TUnit.Assertions;
using TUnit.Core;

namespace SerenaDotnet.Tests;

/// <summary>
/// Сквозная проверка клона `serena-dotnet` вместо `selftest.ps1` (задача 22): инстанс на фикстуре
/// `TestSamples/DiagnosticsForFileSample`, `tools/list`, прогрев языка, `Ready/Partial` и scope «1 solution»,
/// затем диагностика: ошибка в битом `Broken.cs` и отсутствие ошибок в чистом `Clean.cs`.
/// Тест явный: холодный Roslyn и инстанс держат память; фикстура удаляется, инстанс гасится.
/// </summary>
[NotInParallel]
public sealed class CloneSelftestTests
{
	const string BrokenCode = """
		public static class SelftestBroken
		{
			public static int Value()
			{
				int x = ;
				return x
			}
		}
		""";

	[Test]
	[Explicit]
	[Category("Slow")]
	public async Task DiagnosticsForBrokenAndCleanFile()
	{
		var fixtureRoot = Path.Combine(
			ProxyHttp.RepositoryRoot(), "Tools", "serena-dotnet", "TestSamples", "DiagnosticsForFileSample");
		var brokenPath = Path.Combine(fixtureRoot, "Broken.cs");
		DeleteFile(brokenPath);

		await using var proxy = await ProxyHttp.StartAsync(fixtureRoot);
		try
		{
			await proxy.InitializeAsync();

			var tools = (await proxy.ListToolsAsync(TimeSpan.FromMinutes(3)))["result"]?["tools"]?.AsArray()
				?? new JsonArray();
			await Assert.That(tools.Count >= 30).IsTrue();
			await Assert.That(tools.Any(tool => tool?["name"]?.GetValue<string>() == "get_diagnostics_for_file")).IsTrue();
			await Assert.That(tools.Any(tool => tool?["inputSchema"]?["properties"]?["root"] is not null)).IsTrue();

			await proxy.CallToolAsync("warm_language_server", new JsonObject { ["root"] = fixtureRoot });
			var status = await WaitLanguageReadyAsync(proxy, fixtureRoot);
			await Assert.That(status["state"]?.GetValue<string>() is "Ready" or "Partial").IsTrue();
			await Assert.That(status["scope"]?.GetValue<string>() ?? string.Empty).Contains("1 solution");

			// фикстуру создаём после старта языка: так проверяется и регистрация свежего файла
			await File.WriteAllTextAsync(brokenPath, BrokenCode);
			await WaitSymbolAsync(proxy, fixtureRoot);

			var broken = await proxy.CallToolAsync("get_diagnostics_for_file", new JsonObject
			{
				["root"] = fixtureRoot,
				["relative_path"] = "Broken.cs",
				["timeout_seconds"] = 300,
			});
			var brokenText = Text(broken);
			await Assert.That(brokenText.Contains("\"status\": \"unknown\"", StringComparison.Ordinal)).IsFalse();
			await Assert.That(brokenText).Contains("\"Error\"");

			var clean = await proxy.CallToolAsync("get_diagnostics_for_file", new JsonObject
			{
				["root"] = fixtureRoot,
				["relative_path"] = "Clean.cs",
				["timeout_seconds"] = 300,
			});
			var cleanText = Text(clean);
			await Assert.That(cleanText.Contains("\"status\": \"unknown\"", StringComparison.Ordinal)).IsFalse();
			await Assert.That(cleanText.Contains("\"Error\"", StringComparison.Ordinal)).IsFalse();
		}
		finally
		{
			DeleteFile(brokenPath);
			try { await ProxyHttp.StopInstanceAsync(fixtureRoot); }
			catch (Exception) { /* прокси уже нет — инстанс погасит следующий stop */ }
		}
	}

	static async Task<JsonObject> WaitLanguageReadyAsync(ProxyHttp proxy, string root)
	{
		var deadline = DateTime.UtcNow.AddMinutes(15);
		var state = "not started";
		while (DateTime.UtcNow < deadline)
		{
			await Task.Delay(TimeSpan.FromSeconds(5));
			var response = await proxy.CallToolAsync("get_language_server_status", new JsonObject { ["root"] = root });
			var text = Text(response);

			try
			{
				var status = JsonNode.Parse(text)?.AsObject();
				var csharp = status?["csharp"]?.AsObject() ?? status;
				state = csharp?["state"]?.GetValue<string>() ?? "unknown";
				if (state is "Ready" or "Partial") { return csharp!; }
			}
			catch (System.Text.Json.JsonException) { state = "invalid status JSON"; }
		}

		throw new TimeoutException($"язык C# не стал Ready/Partial за 15 минут (state={state})");
	}

	static async Task WaitSymbolAsync(ProxyHttp proxy, string root)
	{
		var deadline = DateTime.UtcNow.AddMinutes(2);
		while (DateTime.UtcNow < deadline)
		{
			var response = await proxy.CallToolAsync("get_symbols_overview", new JsonObject
			{
				["root"] = root,
				["relative_path"] = "Broken.cs",
			});
			if (Text(response).Contains("SelftestBroken", StringComparison.Ordinal)) { return; }

			await Task.Delay(TimeSpan.FromSeconds(5));
		}

		throw new TimeoutException("язык не увидел Broken.cs за 2 минуты");
	}

	static string Text(JsonObject response) => response["result"]?["content"] is JsonArray content
		? string.Join(" | ", content.Select(block => block?["text"]?.GetValue<string>() ?? string.Empty))
		: string.Empty;

	static void DeleteFile(string path)
	{
		try { if (File.Exists(path)) { File.Delete(path); } }
		catch (IOException) { }
		catch (UnauthorizedAccessException) { }
	}
}
