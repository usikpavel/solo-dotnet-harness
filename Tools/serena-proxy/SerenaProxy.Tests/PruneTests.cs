using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using TUnit.Assertions;
using TUnit.Core;

namespace SerenaProxy.Tests;

/// <summary>
/// `prune` (задача 22): мёртвые записи `projects:` в конфиге Serena. Быстрый кейс идёт на временном
/// конфиге (`--config`), поэтому конфиг автора не трогается; медленный поднимает живой инстанс для
/// junction-корня и проверяет, что `prune` гасит его после удаления корня.
/// </summary>
[NotInParallel]
public sealed class PruneTests
{
	[Test]
	public async Task PruneRemovesOnlyDeadEntries_AndKeepsConfigIntact()
	{
		var sandbox = Path.Combine(Path.GetTempPath(), $"serena-prune-{Guid.NewGuid():N}");
		Directory.CreateDirectory(sandbox);

		try
		{
			var alive = Path.Combine(sandbox, "alive-root");
			Directory.CreateDirectory(alive);
			var dead = Path.Combine(sandbox, "dead-root");
			var configPath = Path.Combine(sandbox, "serena_config.yml");

			var original = "projects:\n"
				+ $"- {alive}\n"
				+ $"- {dead}\n"
				+ "gui:\n"
				+ "  theme: dark\n";
			await File.WriteAllTextAsync(configPath, original, new UTF8Encoding(true));

			var userConfig = UserConfigPath();
			var userConfigBefore = Snapshot(userConfig);

			var dryRun = await ProxyCli.RunAsync("prune", "--config", configPath, "--dry-run");
			await Assert.That(dryRun.ExitCode).IsEqualTo(0);
			await Assert.That(dryRun.Output).Contains($"убрал бы: {dead}");
			await Assert.That(dryRun.Output.Contains($"убрал бы: {alive}")).IsFalse();
			await Assert.That(dryRun.Output).Contains("--dry-run: файл не тронут");
			await Assert.That(await File.ReadAllTextAsync(configPath)).IsEqualTo(original);

			var prune = await ProxyCli.RunAsync("prune", "--config", configPath);
			await Assert.That(prune.ExitCode).IsEqualTo(0);
			await Assert.That(prune.Output).Contains($"убираю: {dead}");
			await Assert.That(prune.Output).Contains("OK prune: убрано записей — 1");

			var updatedBytes = await File.ReadAllBytesAsync(configPath);
			await Assert.That(HasUtf8Bom(updatedBytes)).IsTrue();

			var updated = Encoding.UTF8.GetString(updatedBytes, 3, updatedBytes.Length - 3);
			await Assert.That(updated.Contains(dead)).IsFalse();
			await Assert.That(updated).Contains(alive);
			await Assert.That(updated).Contains("gui:\n  theme: dark");

			await Assert.That(Snapshot(userConfig)).IsEqualTo(userConfigBefore);
		}
		finally
		{
			TryDeleteDirectory(sandbox);
		}
	}

	/// <summary>
	/// Медленный кейс: инстанс жив, а каталог корня уже удалён. `prune` обязан убрать запись и погасить
	/// инстанс по pid; после этого в `status` записи о корне нет. Запускать явно: подъём Serena — до
	/// минуты, ~1 ГБ памяти.
	/// </summary>
	[Test]
	[Explicit]
	[Category("Slow")]
	public async Task PruneStopsInstanceOfDeletedJunctionRoot()
	{
		var sandbox = Path.Combine(Path.GetTempPath(), $"serena-prune-live-{Guid.NewGuid():N}");
		Directory.CreateDirectory(sandbox);
		var target = Path.Combine(sandbox, "target");
		var link = Path.Combine(sandbox, "junction-root");
		var configPath = Path.Combine(sandbox, "serena_config.yml");
		Directory.CreateDirectory(target);

		try
		{
			await CreateJunctionAsync(link, target);
			await File.WriteAllTextAsync(
				configPath,
				"projects:\n" + $"- {link}\n" + "gui:\n" + "  theme: dark\n",
				new UTF8Encoding(true));

			var ensure = await ProxyCli.RunAsync("ensure", link);
			await Assert.That(ensure.ExitCode).IsEqualTo(0);
			await Assert.That(HasInstance(await StatusJsonAsync(), link)).IsTrue();

			await DeleteJunctionAsync(link);
			await Assert.That(Directory.Exists(link)).IsFalse();

			var prune = await ProxyCli.RunAsync("prune", "--config", configPath);
			await Assert.That(prune.ExitCode).IsEqualTo(0);
			await Assert.That(prune.Output).Contains("убираю и гашу");
			await Assert.That(prune.Output).Contains("OK prune: убрано записей — 1");
			await Assert.That(HasInstance(await StatusJsonAsync(), link)).IsFalse();
		}
		finally
		{
			// инстанс мог остаться (например, тест упал до `prune`): гасим по корню, потом снимаем связку
			try { await ProxyCli.RunAsync("stop", link); }
			catch (Exception) { /* прокси уже нет — каталог всё равно уберём */ }

			if (Directory.Exists(link)) { await DeleteJunctionAsync(link); }
			TryDeleteDirectory(sandbox);
		}
	}

	static async Task<JsonArray> StatusJsonAsync()
	{
		var status = await ProxyCli.RunAsync("status", "--json");
		await Assert.That(status.ExitCode).IsEqualTo(0);
		return JsonNode.Parse(status.Output)?.AsArray() ?? [];
	}

	static bool HasInstance(JsonArray instances, string root) => instances.Any(instance => string.Equals(
		instance?["root"]?.GetValue<string>(), root, StringComparison.OrdinalIgnoreCase));

	static string UserConfigPath() => Path.Combine(
		Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".serena", "serena_config.yml");

	static string? Snapshot(string path) => File.Exists(path) ? Convert.ToBase64String(File.ReadAllBytes(path)) : null;

	static bool HasUtf8Bom(byte[] bytes) => bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;

	static async Task CreateJunctionAsync(string link, string target)
	{
		var output = await RunCmdAsync("mklink", "/J", link, target);
		if (!Directory.Exists(link))
			throw new InvalidOperationException($"mklink /J не создал связку {link} -> {target}: {output.Trim()}");
	}

	static async Task DeleteJunctionAsync(string link)
	{
		var output = await RunCmdAsync("rmdir", link);
		if (Directory.Exists(link))
			throw new InvalidOperationException($"rmdir не снял связку {link}: {output.Trim()}");
	}

	static async Task<string> RunCmdAsync(params string[] arguments)
	{
		var startInfo = new ProcessStartInfo("cmd.exe")
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
		};
		startInfo.ArgumentList.Add("/c");
		foreach (var argument in arguments) { startInfo.ArgumentList.Add(argument); }

		using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("не удалось запустить cmd.exe");
		var outputTask = process.StandardOutput.ReadToEndAsync();
		var errorTask = process.StandardError.ReadToEndAsync();
		await process.WaitForExitAsync();

		return await outputTask + await errorTask;
	}

	static void TryDeleteDirectory(string path)
	{
		try
		{
			if (Directory.Exists(path)) { Directory.Delete(path, recursive: true); }
		}
		catch (IOException) { }
		catch (UnauthorizedAccessException) { }
	}
}
