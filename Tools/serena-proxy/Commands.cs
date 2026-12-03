using System.CommandLine;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using SerenaProxy.Logging;
using Tools.Common.Text;

namespace SerenaProxy;

/// <summary>
/// Команды над инстансами Serena (задачи 152, 179.1) и их регистрация в System.CommandLine.
/// Логика инстансов живёт в <see cref="InstanceManager"/> (скан процессов, свободный порт, запуск,
/// готовность, гашение дерева); отдельной утилиты `Tools/serena-server` больше нет.
/// Сверх того: `restart` (инстанс, поднятый до сборки дерева, держит битую модель проектов и отдаёт
/// ложные CS0246) и `prune` (уборка из `~/.serena/serena_config.yml` путей снятых worktree).
/// </summary>
static class Commands
{
	/// <summary>
	/// Регистрирует подкоманды: разбор аргументов, справку (`--help`), ошибки и коды возврата считает
	/// System.CommandLine (стандарт разработки инструментов: не самописный парсер).
	/// </summary>
	public static void AddSubcommands(RootCommand root)
	{
		var status = new Command("status", "Живые инстансы: порт, pid, память, держит ли порт, корень.");
		var statusJson = new Option<bool>("--json") { Description = "Вывести JSON (для инструментов)." };
		status.Options.Add(statusJson);
		status.SetAction(parse => RunCli(log => PrintStatus(log, parse.GetValue(statusJson))));
		root.Subcommands.Add(status);

		var ensureRoot = new Argument<string>("root") { Description = "Каталог, для которого поднять инстанс." };
		var ensure = new Command("ensure", "Поднять инстанс для корня (прогрев), печатает порт.");
		ensure.Arguments.Add(ensureRoot);
		ensure.SetAction(parseResult => RunCli(log => Ensure(log, parseResult.GetValue(ensureRoot)!)));
		root.Subcommands.Add(ensure);

		// у `stop` корень необязателен: без него работает `--all`
		var stopRoot = new Argument<string>("root")
		{
			Description = "Каталог, инстанс которого погасить.",
			DefaultValueFactory = _ => string.Empty,
		};
		var stopAll = new Option<bool>("--all")
		{
			Description = "Погасить все живые инстансы на машине (перед перезагрузкой студии).",
		};
		var stop = new Command("stop", "Погасить инстанс корня.");
		stop.Arguments.Add(stopRoot);
		stop.Options.Add(stopAll);
		stop.SetAction(parseResult => RunCli(log => parseResult.GetValue(stopAll)
			? StopAll(log)
			: Stop(log, parseResult.GetValue(stopRoot)!)));
		root.Subcommands.Add(stop);

		var restartRoot = new Argument<string>("root") { Description = "Каталог, инстанс которого перезапустить." };
		var restart = new Command("restart", "Погасить и поднять заново — перечитать модель проектов.");
		restart.Arguments.Add(restartRoot);
		restart.SetAction(parseResult => RunCli(log => Restart(log, parseResult.GetValue(restartRoot)!)));
		root.Subcommands.Add(restart);

		var dryRun = new Option<bool>("--dry-run") { Description = "Только показать, что было бы убрано." };
		var pruneConfig = new Option<string?>("--config")
		{
			Description = "Конфиг Serena (по умолчанию ~/.serena/serena_config.yml).",
		};
		var prune = new Command("prune", "Убрать из конфига Serena пути, которых нет на диске.");
		prune.Options.Add(dryRun);
		prune.Options.Add(pruneConfig);
		prune.SetAction(parseResult => RunCli(log => Prune(
			log, parseResult.GetValue(dryRun), parseResult.GetValue(pruneConfig))));
		root.Subcommands.Add(prune);

		// `nudge` — переподключить Comate после проигранной гонки старта (задача 212): клиент делает одну
		// попытку раньше, чем задача VS Code создаст процесс прокси, и сам не повторяет
		var nudgeConfig = new Option<string?>("--config")
		{
			Description = "MCP-конфиг клиента (по умолчанию <корень репозитория>\\.comate\\mcp.json).",
		};
		var nudgePort = new Option<int>("--port")
		{
			Description = "Порт прокси, к которому клиент должен переподключиться (по умолчанию 9181).",
			DefaultValueFactory = _ => 9181,
		};
		var nudge = new Command("nudge", "Заставить Comate переподключиться: правка url в конфиге туда и обратно.");
		nudge.Options.Add(nudgeConfig);
		nudge.Options.Add(nudgePort);
		nudge.SetAction(parseResult => RunCli(log => ComateNudge.Run(
			parseResult.GetValue(nudgeConfig), parseResult.GetValue(nudgePort), log)));
		root.Subcommands.Add(nudge);

		// `help` — привычная команда из README; печатает ту же справку, что и `--help`
		var help = new Command("help", "Эта справка.");
		help.SetAction(_ => root.Parse(["--help"]).Invoke());
		root.Subcommands.Add(help);
	}

	/// <summary>Обвязка CLI-команд: свой лог-файл рядом с exe, код возврата — из действия.</summary>
	static int RunCli(Func<ILogger, int> action)
	{
		ConsoleOutput.Utf8();

		using var loggerFactory = ProxyLogFactory.Create(
			Path.Combine(AppContext.BaseDirectory, "serena-proxy-cli.log"), console: false);

		try
		{
			return action(loggerFactory.CreateLogger("serena-proxy-cli"));
		}
		catch (SerenaException error)
		{
			Console.Error.WriteLine($"ОШИБКА: {error.Message}");
			return 1;
		}
	}

	/// <summary>Живые инстансы: порт, pid, память, держит ли порт, корень.</summary>
	static int PrintStatus(ILogger log, bool json)
	{
		var instances = InstanceManager.Scan(log);

		if (json)
		{
			Console.WriteLine(JsonSerializer.Serialize(
				instances
					.OrderBy(instance => instance.Port)
					.Select(instance => new StatusInstanceDto(
						instance.Port, instance.Pid, instance.MemoryMB, instance.Listens, instance.Root)),
				JsonOptions));
			return 0;
		}

		if (instances.Count == 0) { Console.WriteLine("no serena servers"); return 0; }

		Console.WriteLine();
		Console.WriteLine("{0,-6} {1,-6} {2,-4} {3,-7} {4,-6} {5}", "Port", "Pid", "MB", "Listen", "State", "Project");
		Console.WriteLine("{0,-6} {1,-6} {2,-4} {3,-7} {4,-6} {5}", "----", "---", "--", "------", "-----", "-------");

		foreach (var instance in instances.OrderBy(instance => instance.Port))
		{
			Console.WriteLine("{0,-6} {1,-6} {2,-4} {3,-7} {4,-6} {5}",
				instance.Port,
				instance.Pid,
				instance.MemoryMB,
				instance.Listens ? "yes" : "no",
				instance.Listens ? "ok" : "dup",
				instance.Root);
		}

		var duplicates = instances.Count(instance => !instance.Listens);
		if (duplicates > 0)
		{
			Console.WriteLine($"NOTE {duplicates} process(es) do not hold their port (state=dup): `stop \"<путь>\"` cleans them up");
		}

		return 0;
	}

	static int Ensure(ILogger log, string root)
	{
		var started = InstanceManager.Ensure(RequireRoot(root, "ensure"), RepoRoot(), log);
		Console.WriteLine(started.StartedByProxy
			? $"OK start port={started.Port} project={root}"
			: $"OK reuse port={started.Port} project={root}");
		return 0;
	}

	static int Stop(ILogger log, string root)
	{
		InstanceManager.Stop(RequireRoot(root, "stop"), log);
		Console.WriteLine($"OK stop project={root}");
		return 0;
	}

	/// <summary>Погасить все живые инстансы — перед перезагрузкой студии или снятием нескольких worktree.</summary>
	static int StopAll(ILogger log)
	{
		var instances = InstanceManager.Scan(log);
		if (instances.Count == 0) { Console.WriteLine("OK гасить нечего: живых инстансов нет"); return 0; }

		foreach (var instance in instances) { InstanceManager.Stop(instance.Root, log); }
		Console.WriteLine($"OK stop --all: погашено {instances.Count}");
		return 0;
	}

	/// <summary>
	/// Погасить и поднять заново — инстанс перечитывает модель проектов. Нужно после сборки дерева
	/// (worktree): поднятый до неё инстанс держит битую модель и отдаёт лавину ложных CS0246.
	/// </summary>
	static int Restart(ILogger log, string root)
	{
		var target = RequireRoot(root, "restart");
		InstanceManager.Stop(target, log);
		var started = InstanceManager.Ensure(target, RepoRoot(), log);
		Console.WriteLine($"OK restart port={started.Port} project={root}");
		return 0;
	}

	/// <summary>
	/// Убрать из конфига Serena пути, которых нет на диске (следы снятых worktree), и погасить их
	/// инстансы, если те ещё живы. `--config` подменяет пользовательский файл — так тест не трогает
	/// конфиг автора. Разбор и правку файла делает <see cref="SerenaConfig"/>.
	/// </summary>
	static int Prune(ILogger log, bool dryRun, string? configPath)
	{
		var path = string.IsNullOrWhiteSpace(configPath) ? SerenaConfig.DefaultPath : configPath;
		if (!File.Exists(path))
		{
			Console.WriteLine($"OK убирать нечего: {path} не найден");
			return 0;
		}

		var (text, hasBom) = SerenaConfig.Read(path);
		var entries = SerenaConfig.Entries(text);
		var dead = entries.Where(entry => !Directory.Exists(entry.Root)).ToList();
		if (dead.Count == 0) { Console.WriteLine($"OK убирать нечего: все пути в {path} на диске есть"); return 0; }

		var liveByRoot = InstanceManager.Scan(log)
			.GroupBy(instance => instance.Root, StringComparer.OrdinalIgnoreCase)
			.ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

		foreach (var entry in dead)
		{
			if (!liveByRoot.TryGetValue(entry.Root, out var instance))
			{
				Console.WriteLine($"{(dryRun ? "убрал бы" : "убираю")}: {entry.Root}");
				continue;
			}

			if (dryRun)
			{
				Console.WriteLine($"убрал бы и погасил бы (port={instance.Port} pid={instance.Pid}): {entry.Root}");
				continue;
			}

			InstanceManager.Stop(entry.Root, log);
			Console.WriteLine($"убираю и гашу (port={instance.Port} pid={instance.Pid}): {entry.Root}");
		}

		if (dryRun) { Console.WriteLine("--dry-run: файл не тронут"); return 0; }

		var updated = SerenaConfig.Without(text, dead);
		SerenaConfig.AssertEntries(updated, entries.Where(entry => !dead.Contains(entry)).Select(entry => entry.Root));
		SerenaConfig.Write(path, updated, hasBom);
		Console.WriteLine($"OK prune: убрано записей — {dead.Count}, файл {path}");
		return 0;
	}

	static string RepoRoot() => RepoLayout.FindRepoRoot() ?? Environment.CurrentDirectory;

	/// <summary>Путь передаём как есть: с ним сравнивается строка `--project` живого сервера.</summary>
	static string RequireRoot(string? root, string command) =>
		string.IsNullOrWhiteSpace(root)
			? throw new SerenaException($"команда `{command}` требует каталог: serena-proxy {command} \"<путь>\"")
			: root.Trim();

	static readonly JsonSerializerOptions JsonOptions = new()
	{
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
	};

	/// <summary>
	/// Строка `status --json`: имена полей — контракт для `Tools/worktree`. Меняешь — поправь потребителя
	/// (`Tools/worktree/Worktree/Features/Status/SerenaClient.cs`).
	/// </summary>
	sealed record StatusInstanceDto(
		[property: JsonPropertyName("port")] int Port,
		[property: JsonPropertyName("pid")] int Pid,
		[property: JsonPropertyName("memoryMb")] int MemoryMb,
		[property: JsonPropertyName("listens")] bool Listens,
		[property: JsonPropertyName("root")] string Root);

}
