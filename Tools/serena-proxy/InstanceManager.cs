using System.Diagnostics;
using System.Management;
using System.Net.NetworkInformation;
using Microsoft.Extensions.Logging;

using System.Text.RegularExpressions;
using Tools.Common.Processes;
using Tools.Common.Repo;

namespace SerenaProxy;

/// <summary>Живой инстанс Serena: порт, pid, корень, память и держит ли процесс свой порт.</summary>
readonly record struct LiveInstance(int Port, int Pid, string Root, int MemoryMB, bool Listens);

/// <summary>
/// Инстансы Serena: скан процессов, свободный порт, запуск, ожидание готовности, гашение дерева процессов.
/// Раньше это делал PowerShell-скрипт `Tools/serena-server`; по решению автора (14.10.2026, задача 179.1)
/// команды относятся к прокси, отдельной утилиты нет.
/// </summary>
static class InstanceManager
{
	/// <summary>
	/// Бэкенд сервера: serena-dotnet (наш клон, дефолт) или serena (oraios, старый путь — у нас он больше
	/// не используется). Задаётся `--backend`, иначе SERENA_BACKEND.
	/// </summary>
	public static string Backend { get; private set; } =
		Environment.GetEnvironmentVariable("SERENA_BACKEND") is { Length: > 0 } fromEnv ? fromEnv : "serena-dotnet";

	/// <summary>Задать бэкенд аргументом `--backend`; пустая строка — оставить значение по умолчанию.</summary>
	public static void UseBackend(string? backend)
	{
		if (!string.IsNullOrWhiteSpace(backend)) { Backend = backend; }
	}

	static int firstPort = 9182;

	/// <summary>Задать первый порт пула инстансов аргументом `--first-port`; иначе 9182.</summary>
	public static void UseFirstPort(int? port)
	{
		if (port is > 0) { firstPort = port.Value; }
	}

	const int EnsureTimeoutMs = 240_000;
	const int StopTimeoutMs = 30_000;
	const int PollIntervalMs = 150;

	static readonly Regex PortPattern = new(@"--port\s+(\d+)", RegexOptions.Compiled);
	static readonly Regex ProjectPattern = new(@"--project\s+(?:""([^""]+)""|(\S+))", RegexOptions.Compiled);

	/// <summary>Порт инстанса и признак того, что его подняли мы (а не нашли живой чужой).</summary>
	public readonly record struct Started(int Port, bool StartedByProxy);

	/// <summary>Таблица портов машины: кто слушает и какие порты вообще заняты.</summary>
	readonly record struct PortTable(Dictionary<int, HashSet<int>> ListenByPid, HashSet<int> ListenPorts, HashSet<int> UsedPorts);

	/// <summary>Каталог логов инстансов: рядом с exe, чтобы каталог сборки был самодостаточен.</summary>
	public static string LogDir => Path.Combine(AppContext.BaseDirectory, "instances");

	/// <summary>Маркер командной строки сервера: у oraios это start-mcp-server, у нашего клона - serve.</summary>
	static string Marker => Backend == "serena-dotnet" ? "serve --transport streamable-http" : "start-mcp-server";

	public static IReadOnlyList<LiveInstance> Scan(ILogger log)
	{
		var ports = ReadPortTable(log);

		var candidates = new List<(int Pid, int ParentPid, string CommandLine)>();
		try
		{
			using var searcher = new ManagementObjectSearcher(
				$"SELECT ProcessId, ParentProcessId, CommandLine FROM Win32_Process WHERE CommandLine LIKE '%{Marker}%'");

			foreach (var item in searcher.Get().Cast<ManagementBaseObject>())
			{
				var commandLine = item["CommandLine"] as string;
				if (string.IsNullOrEmpty(commandLine)) { continue; }

				candidates.Add((
					Convert.ToInt32(item["ProcessId"]),
					Convert.ToInt32(item["ParentProcessId"]),
					commandLine));
			}
		}
		catch (ManagementException error)
		{
			log.LogInformation("скан процессов не удался: {Message}", error.Message);
			return [];
		}

		// у oraios сервер - цепочка из нескольких процессов, порт держит только последнее звено:
		// родителей отбрасываем, иначе один сервер попадёт в таблицу несколько раз
		var parentIds = candidates.Select(candidate => candidate.ParentPid).ToHashSet();

		var instances = new List<LiveInstance>();
		foreach (var (pid, _, commandLine) in candidates)
		{
			if (parentIds.Contains(pid)) { continue; }

			var portMatch = PortPattern.Match(commandLine);
			var projectMatch = ProjectPattern.Match(commandLine);
			if (!portMatch.Success || !projectMatch.Success) { continue; }

			var project = projectMatch.Groups[1].Success ? projectMatch.Groups[1].Value : projectMatch.Groups[2].Value;
			var port = int.Parse(portMatch.Groups[1].Value);
			var listens = ports.ListenByPid.TryGetValue(pid, out var own) && own.Contains(port);

			instances.Add(new LiveInstance(port, pid, project, MemoryMB(pid), listens));
		}

		return instances;
	}

	public static Started Ensure(string root, string repoRoot, ILogger log)
	{
		var fullRoot = Path.GetFullPath(root);
		HoldTreeJob(fullRoot, log);
		var instances = Scan(log);


		var live = instances.FirstOrDefault(instance => SamePath(instance.Root, fullRoot) && instance.Listens);
		if (live.Pid != 0)
		{
			log.LogInformation("reuse port={Port} pid={Pid} root={FullRoot}", live.Port, live.Pid, fullRoot);
			return new Started(live.Port, false);
		}

		foreach (var dup in instances.Where(instance => SamePath(instance.Root, fullRoot) && !instance.Listens))
		{
			log.LogInformation("WARN dup pid={Pid} port={Port} не держит порт", dup.Pid, dup.Port);
		}

		var port = FreePort(ReadPortTable(log).UsedPorts);
		var (exe, arguments, environment) = LaunchCommand(repoRoot, fullRoot, port);
		var (outLog, errLog) = LogPaths(port);
		Directory.CreateDirectory(LogDir);

		log.LogInformation("RUN {Exe} {Arguments}", exe, arguments);

		// сервер запускаем через cmd с перенаправлением в файлы и через ShellExecute: так он не
		// наследует наши хендлы. Иначе (а) выход CLI-команды ломает серверу поток вывода, а
		// (б) вызвавший CLI процесс ждёт закрытия унаследованного пайпа и висит, пока жив сервер
		var startInfo = new ProcessStartInfo
		{
			FileName = "cmd.exe",
			Arguments = $"/c start \"\" /b \"{exe}\" {arguments} 1> \"{outLog}\" 2> \"{errLog}\"",
			WorkingDirectory = repoRoot,
			UseShellExecute = true,
			WindowStyle = ProcessWindowStyle.Hidden,
		};

		// ShellExecute не умеет startInfo.Environment: переменные задаём в своём процессе — дочерний унаследует
		foreach (var (key, value) in environment) { Environment.SetEnvironmentVariable(key, value); }

		if (Process.Start(startInfo) is null) { throw new SerenaException($"не удалось запустить {exe}"); }

		// порт открывается быстро, а ждать его секундами незачем: опрос 150 мс по лёгкому списку
		// слушателей, WMI — один раз, когда порт уже слушает. Возвращает pid владельца порта (0 — не узнали).
		var pid = WaitReady(exe, port, errLog);
		log.LogInformation("start port={Port} pid={Pid} root={FullRoot}", port, pid, fullRoot);
		return new Started(port, true);
	}

	public static void Stop(string root, ILogger log)
	{
		var fullRoot = Path.GetFullPath(root);
		ClearTreeJob(fullRoot, log);

		foreach (var instance in Scan(log).Where(instance => SamePath(instance.Root, fullRoot)))
		{
			KillTree(instance.Pid, log);
			log.LogInformation("STOP pid={Pid} port={Port} root={Root}", instance.Pid, instance.Port, instance.Root);
		}
	}

	/// <summary>
	/// Контейнеры дерева, которые держит этот процесс (задача 204). Сборки вступают в них по имени, а
	/// открытыми держим их мы: закрылось окно — узлы MSBuild, сервер и `VBCSCompiler` умирают вместе с нами.
	/// </summary>
	static readonly Dictionary<string, TreeJob> TreeJobs = new(StringComparer.OrdinalIgnoreCase);
	static readonly object TreeJobsGate = new();

	/// <summary>
	/// Взять контейнер корня: он переживёт отдельные сборки, а умрёт вместе с прокси (или с `stop`).
	/// Инстанс в него не вступает — контейнер нужен сборкам, а не серверу.
	/// </summary>
	static void HoldTreeJob(string root, ILogger log)
	{
		lock (TreeJobsGate)
		{
			if (TreeJobs.ContainsKey(root)) { return; }

			var job = TreeJob.TryHold(root, out var error);
			if (job is null)
			{
				log.LogWarning("контейнер дерева {Root} не создан ({Error}): узлы сборки останутся в системе", root, error);
				return;
			}

			TreeJobs[root] = job;
			log.LogInformation("контейнер дерева {Root}: {Name}", root, TreeJob.NameFor(root));
		}
	}

	/// <summary>Погасить содержимое контейнера корня: узлы сборки умирают сразу, не дожидаясь закрытия окна.</summary>
	public static void ClearTreeJob(string root, ILogger log)
	{
		if (TreeJob.TryTerminate(root, out var error)) { log.LogInformation("контейнер дерева {Root} погашен", root); }
		else if (error is not null) { log.LogWarning("контейнер дерева {Root} не погашен: {Error}", root, error); }

		lock (TreeJobsGate)
		{
			if (TreeJobs.Remove(root, out var held)) { held.Dispose(); }
		}
	}

	/// <summary>Гасим инстанс по pid: нужно для `prune` — каталога корня уже нет, а процесс жив.</summary>>
	public static void KillByPid(int pid, ILogger log)
	{
		var startInfo = new ProcessStartInfo
		{
			FileName = "taskkill.exe",
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			CreateNoWindow = true,
			Arguments = $"/PID {pid} /T /F",
		};

		using var process = Process.Start(startInfo) ?? throw new SerenaException("не удалось запустить taskkill");
		var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
		process.WaitForExit(StopTimeoutMs);

		log.LogInformation("taskkill /PID {Pid} /T /F -> {Trim}", pid, output.Trim());
	}

	/// <summary>Команда запуска и переменные окружения для инстанса выбранного бэкенда.</summary>
	static (string Exe, string Arguments, Dictionary<string, string> Environment) LaunchCommand(string repoRoot, string root, int port)
	{
		var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		if (Backend == "serena-dotnet")
		{
			var exe = Path.Combine(repoRoot, "Tools", "serena-dotnet", "upstream", "src", "Serena.Cli", "bin", "Release", "net10.0", "serena.exe");
			if (!File.Exists(exe))
			{
				throw new SerenaException($"сервер клона не собран: {exe} — соберите Tools\\serena-dotnet\\run.cmd build");
			}

			// клон отказывается открывать workspace, если в дереве больше одного решения (в нашем корне
			// второе - сам клон), поэтому scope задаём переменной; в дерево ничего не пишем
			var solution = HarnessSettings.SolutionPath(root);
			if (File.Exists(solution)) { environment["SERENA_CSHARP_SOLUTIONS"] = solution; }

			return (exe, $"serve --transport streamable-http --port {port} --project \"{root}\"", environment);
		}

		var serenaExe = ResolveSerenaExe();
		return (serenaExe, $"start-mcp-server --transport streamable-http --port {port} --project \"{root}\" --context ide", environment);
	}

	/// <summary>serena.exe бэкенда oraios: из PATH, иначе из пользовательского каталога установки.</summary>
	static string ResolveSerenaExe()
	{
		var pathVariable = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
		foreach (var directory in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
		{
			var candidate = Path.Combine(directory.Trim(), "serena.exe");
			if (File.Exists(candidate)) { return candidate; }
		}

		var fallback = Path.Combine(
			Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "serena.exe");
		if (File.Exists(fallback)) { return fallback; }

		throw new SerenaException("serena.exe не найден: добавьте его в PATH или соберите бэкенд serena-dotnet");
	}

	static int WaitReady(string exe, int port, string errLog)
	{
		var deadline = Environment.TickCount64 + EnsureTimeoutMs;
		while (Environment.TickCount64 < deadline)
		{
			Thread.Sleep(PollIntervalMs);

			// лёгкая проверка: список слушателей берётся из таблиц ядра, без WMI на каждом шаге
			if (!IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(endpoint => endpoint.Port == port)) { continue; }

			// порт уже слушает: pid владельца — один раз, из таблицы портов
			foreach (var (pid, own) in ReadPortTable(null).ListenByPid)
			{
				if (own.Contains(port)) { return pid; }
			}

			return 0;
		}

		var tail = File.Exists(errLog) ? string.Join(" | ", File.ReadLines(errLog).TakeLast(3)) : "лог пуст";
		throw new SerenaException($"сервер {exe} не открыл порт {port} за {EnsureTimeoutMs / 1000} с: {tail}");
	}

	static void KillTree(int pid, ILogger log)
	{
		try
		{
			using var process = Process.GetProcessById(pid);
			process.Kill(entireProcessTree: true);
			process.WaitForExit(StopTimeoutMs);
		}
		catch (ArgumentException)
		{
			// процесса уже нет - цель достигнута
		}
		catch (Exception error) when (error is System.ComponentModel.Win32Exception or NotSupportedException or InvalidOperationException)
		{
			log.LogInformation("Process.Kill не сработал ({Message}) — гашу через taskkill", error.Message);
			KillByPid(pid, log);
		}
	}

	static PortTable ReadPortTable(ILogger? log)
	{
		var listenByPid = new Dictionary<int, HashSet<int>>();
		var listenPorts = new HashSet<int>();
		var usedPorts = new HashSet<int>();

		try
		{
			using var searcher = new ManagementObjectSearcher(
				"root\\StandardCimv2", "SELECT LocalPort, OwningProcess, State FROM MSFT_NetTCPConnection");

			foreach (var item in searcher.Get().Cast<ManagementBaseObject>())
			{
				var port = Convert.ToInt32(item["LocalPort"]);
				var owner = Convert.ToInt32(item["OwningProcess"]);
				var state = Convert.ToInt32(item["State"]);

				usedPorts.Add(port);

				// State 2 = Listen
				if (state == 2)
				{
					listenPorts.Add(port);
					if (!listenByPid.TryGetValue(owner, out var own)) { listenByPid[owner] = own = []; }
					own.Add(port);
				}
			}

			return new PortTable(listenByPid, listenPorts, usedPorts);
		}
		catch (ManagementException error)
		{
			log?.LogInformation("MSFT_NetTCPConnection недоступен ({Message}) — беру список слушающих портов без владельцев", error.Message);
		}

		// запасной путь: список слушающих портов без привязки к процессу
		foreach (var listener in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
		{
			listenPorts.Add(listener.Port);
			usedPorts.Add(listener.Port);
		}

		return new PortTable(listenByPid, listenPorts, usedPorts);
	}

	static int FreePort(HashSet<int> usedPorts)
	{
		var candidate = firstPort;
		while (usedPorts.Contains(candidate)) { candidate++; }
		return candidate;
	}

	static (string Out, string Err) LogPaths(int port) =>
		(Path.Combine(LogDir, $"serena-{port}.out.log"), Path.Combine(LogDir, $"serena-{port}.err.log"));


	static int MemoryMB(int pid)
	{
		try
		{
			using var process = Process.GetProcessById(pid);
			return (int)Math.Round(process.WorkingSet64 / (1024.0 * 1024.0));
		}
		catch (ArgumentException)
		{
			return 0;
		}
	}

	static bool SamePath(string left, string right) =>
		string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);

	static string Normalize(string path) =>
		Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}
