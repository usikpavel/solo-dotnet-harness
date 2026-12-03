using System.Text.Json;
using System.Text.Json.Nodes;
using System.CommandLine;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

using SerenaProxy;
using SerenaProxy.Logging;
using Tools.Common.Processes;

// Прокси Windows-only: WMI (System.Management), job objects, имена `Local\...`. Атрибут сборки снимает
// CA1416 внутри проекта и предупреждает того, кто позовёт его с другой платформы.
[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

// Прокси MCP к Serena: одна точка входа на все каталоги (задачи 151.2-151.6).
//
// Транспортов два:
//   stdio - клиент (Comate) запускает свою копию прокси; корень сессии приходит из roots/list,
//           потому что stdin/stdout - общий канал с клиентом;
//   http  - прокси поднимает задача VS Code, все агенты цепляются к одному процессу; корень по
//           умолчанию задаёт запускающий (--root или SERENA_PROXY_DEFAULT_ROOT), конкретный вызов
//           уточняется аргументом root. Спрашивать клиента про корни (roots/list) здесь нельзя:
//           в POST обратного канала нет, для этого нужен SSE-поток сервер->клиент.
//
// Запросы обрабатываются параллельно (запрос - Task), ответ отдаёт транспорт. В stdout идёт только
// JSON-RPC, всё остальное - в лог.

const string ProxyVersion = "1.0";
const string HealthToolName = "serena_health";   // инструмент самого прокси, а не Serena
const int ClientRequestIdBase = 900_000;   // свои id для запросов к клиенту (roots/list)
const int RootsTimeoutMs = 3_000;          // Comate отвечает на roots/list за миллисекунды; ждём мало
const int ReadyTimeoutMs = 4_000;          // сколько ждём готовности инстанса, прежде чем сказать «повторите»
const int SelfNudgeWaitMs = 3_000;         // сколько ждём initialize клиента после старта, прежде чем переключать url

// --- аргументы и команды (System.CommandLine): разбор, справку и сообщения об ошибках считает библиотека ---
var transportOption = new Option<string>("--transport")
{
	Description = "Транспорт MCP: stdio (по умолчанию) или http.",
	DefaultValueFactory = _ => "stdio",
	Recursive = true,
};
var portOption = new Option<int>("--port")
{
	Description = "Порт HTTP-транспорта (по умолчанию 9181).",
	DefaultValueFactory = _ => 9181,
	Recursive = true,
};
var firstPortOption = new Option<int?>("--first-port")
{
	Description = "Первый порт пула инстансов Serena (по умолчанию 9182).",
	Recursive = true,
};
var rootOption = new Option<string?>("--root")
{
	Description = "Каталог по умолчанию (иначе SERENA_PROXY_DEFAULT_ROOT, иначе корень репозитория).",
	Recursive = true,
};
var backendOption = new Option<string?>("--backend")
{
	Description = "Бэкенд инстансов: serena-dotnet (по умолчанию) или serena.",
	Recursive = true,
};
var selfNudgeOption = new Option<string>("--self-nudge")
{
	Description = "Переключать url в .comate/mcp.json, если клиент не пришёл после старта: on (по умолчанию) или off.",
	DefaultValueFactory = _ => "on",
	Recursive = true,
};

var rootCommand = new RootCommand("serena-proxy — прокси MCP к Serena: MCP-сервер (stdio или http) либо команды над инстансами.");
rootCommand.Options.Add(transportOption);
rootCommand.Options.Add(portOption);
rootCommand.Options.Add(firstPortOption);
rootCommand.Options.Add(rootOption);
rootCommand.Options.Add(backendOption);
rootCommand.Options.Add(selfNudgeOption);
Commands.AddSubcommands(rootCommand);

// без действия у команды с подкомандами разбор требует подкоманду («Required command was not provided»),
// а сервер запускается сам по себе: действия достаточно пустого — работа идёт ниже, в top-level потоке
rootCommand.SetAction(_ => 0);

var parseResult = rootCommand.Parse(Environment.GetCommandLineArgs()[1..]);

// подкоманда, `--help`/`--version` или ошибка разбора: печатает и считает код сама библиотека
if (parseResult.Errors.Count > 0 || parseResult.CommandResult.Command is not RootCommand)
{
	return parseResult.Invoke();
}

string transport = parseResult.GetValue(transportOption) ?? "stdio";
int port = parseResult.GetValue(portOption);
bool selfNudge = !string.Equals(parseResult.GetValue(selfNudgeOption), "off", StringComparison.OrdinalIgnoreCase);
string? rootArgument = parseResult.GetValue(rootOption);
InstanceManager.UseBackend(parseResult.GetValue(backendOption));
InstanceManager.UseFirstPort(parseResult.GetValue(firstPortOption));

var logPath = Environment.GetEnvironmentVariable("SERENA_PROXY_LOG")
	?? Path.Combine(AppContext.BaseDirectory, "serena-proxy.log");
using var loggerFactory = ProxyLogFactory.Create(logPath, console: transport == "http");
var log = loggerFactory.CreateLogger("serena-proxy");

var repoRoot = RepoLayout.FindRepoRoot();
var defaultRoot = rootArgument
	?? Environment.GetEnvironmentVariable("SERENA_PROXY_DEFAULT_ROOT")
	?? repoRoot
	?? Environment.CurrentDirectory;

log.LogInformation("=== start pid={ProcessId} transport={Transport} port={Port} cwd={Cwd} repo={Repo} defaultRoot={DefaultRoot} log={LogPath}",
	Environment.ProcessId, transport, port, Environment.CurrentDirectory, repoRoot ?? "(не найден)", defaultRoot, logPath);

// каталог сборки переносим целиком: логи инстансов пишутся рядом с exe
log.LogInformation("backend: {Backend}, логи инстансов: {LogDir}", InstanceManager.Backend, InstanceManager.LogDir);


var pool = new SerenaPool(repoRoot ?? Environment.CurrentDirectory, log);

var writeLock = new object();                                                   // ответы пишутся из нескольких задач
var cancellations = new Cancellations();                                        // идущие вызовы для notifications/cancelled
var clientRequests = new Dictionary<int, TaskCompletionSource<JsonNode?>>();     // наши запросы к клиенту: id -> ожидание
var incoming = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
var rootsGate = new SemaphoreSlim(1, 1);                                         // roots/list спрашиваем по одному разу
var nextClientRequestId = ClientRequestIdBase;
var toolsGate = new object();                                                   // singleton tools/list от Serena
JsonArray? toolsSnapshot = null;
string? sessionRoot = null;
var rootsStale = true;

// --- ответы клиенту ---

void Send(JsonObject message)
{
	lock (writeLock)
	{
		Console.Out.WriteLine(message.ToJsonString());
		Console.Out.Flush();
	}
}

static JsonObject? Ok(JsonNode? id, JsonNode? result) => id is null
	? null
	: new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id.DeepClone(), ["result"] = result };

static JsonObject? Fail(JsonNode? id, int code, string message) => id is null
	? null
	: new JsonObject
	{
		["jsonrpc"] = "2.0",
		["id"] = id.DeepClone(),
		["error"] = new JsonObject { ["code"] = code, ["message"] = message },
	};

static JsonObject ToolError(string text) => new()
{
	["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
	["isError"] = true,
};

static string NotReadyText(string root) => $"прокси Serena: инстанс для {root} ещё поднимается - повторите вызов";

// агент получает инструкцию от самого прокси: что это, куда уходят вызовы и как работать в другом каталоге
string ProxyInstructions() =>
	"Это прокси к Serena: имена инструментов и их параметры такие же, как у неё, работает всё как обычно.\n\n"
	+ $"Каталог по умолчанию ({defaultRoot}) больше не подставляется. "
	+ "Аргумент root обязателен в каждом tools/call: передай root=\"D:\\путь\\к\\дереву\" - прокси сам поднимет "
	+ "или найдёт для него инстанс Serena. Без root прокси вернёт ошибку и вызов не выполнит.\n\n"
	+ "Serena напрямую не запускай и её адреса в конфиги не прописывай: точка входа одна - этот прокси. "
	+ "Первый вызов в новом каталоге может ответить «инстанс ещё поднимается - повторите вызов»: подожди "
	+ "и повтори, инстанс поднимается в фоне (холодный старт до ~30 с).";

// --- корень сессии (только stdio) ---

// спрашиваем у клиента корни: ответ придёт в общую очередь, ждём его по id, не читая stdin сами
async Task<string?> AskRootsAsync()
{
	var id = Interlocked.Increment(ref nextClientRequestId);
	var waiting = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);

	lock (clientRequests) { clientRequests[id] = waiting; }

	Send(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = "roots/list", ["params"] = new JsonObject() });
	log.LogInformation("-> roots/list (id={Id})", id);

	var answered = await Task.WhenAny(waiting.Task, Task.Delay(RootsTimeoutMs));

	lock (clientRequests) { clientRequests.Remove(id); }
	if (answered != waiting.Task)
	{
		log.LogInformation("roots/list: ответа нет за {RootsTimeoutMs} с", RootsTimeoutMs / 1000);
		return null;
	}

	var message = await waiting.Task;
	if (message?["result"]?["roots"] is not JsonArray roots || roots.Count == 0) { return null; }

	foreach (var root in roots) { log.LogInformation("root: {Uri}", root?["uri"]); }
	if (roots.Count > 1)
	{
		log.LogInformation("корней в roots/list: {Count}; корень сессии - первый, остальные доступны через root в вызове", roots.Count);
	}

	return ToPath(roots[0]?["uri"]?.GetValue<string>());
}

static string? ToPath(string? uri)
{
	if (string.IsNullOrWhiteSpace(uri)) { return null; }

	try
	{
		var path = Uri.UnescapeDataString(new Uri(uri).LocalPath);

		// Comate присылает file:///d%3A/... (двоеточие закодировано), и LocalPath даёт "/d:/..." -
		// убираем ведущий слэш перед буквой диска, иначе путь не опознаётся как каталог
		if (path.Length > 2 && path[0] == '/' && path[2] == ':') { path = path[1..]; }

		return path;
	}
	catch (UriFormatException) { return null; }
}

// корень сессии: сначала спрашиваем клиента, если он ничего не дал - берём запасной из конфига.
// Спрашиваем по одному разу: параллельные вызовы ждут на семафоре, а не шлют свои roots/list.
// Тут же прогреваем инстанс - пока агент думает, Serena успевает подняться
async Task<string> EnsureSessionRootAsync()
{
	await rootsGate.WaitAsync();
	try
	{
		if (sessionRoot is not null && !rootsStale) { return sessionRoot; }

		var fromRoots = await AskRootsAsync();
		rootsStale = false;

		var root = fromRoots ?? sessionRoot ?? defaultRoot;
		if (fromRoots is null) { log.LogInformation("roots/list пуст - беру корень {Root}", root); }
		else { log.LogInformation("session root={Root}", root); }

		sessionRoot = root;
		pool.WarmUp(root);
		return root;
	}
	finally { rootsGate.Release(); }
}

// --- инстансы ---

// ждём готовности инстанса ограниченное время: холодный старт Serena (подъём + инициализация) дольше
// таймаута клиента на запрос, поэтому вместо «повиснуть до отмены» отвечаем понятной ошибкой -
// агент повторит вызов и попадёт в уже поднятый инстанс. Подъём при этом не бросаем
async Task<SerenaClient> GetReadyAsync(string root, int timeoutMs = ReadyTimeoutMs)
{
	var started = pool.GetAsync(root);
	if (await Task.WhenAny(started, Task.Delay(timeoutMs)) != started)
	{
		log.LogInformation("инстанс {Root} ещё поднимается (ждали {Timeout} мс) - отвечаю «повторите вызов»", root, timeoutMs);
		_ = started.ContinueWith(
			finished =>
			{
				if (finished.IsFaulted) { log.LogWarning("инстанс {Root} не поднялся: {Message}", root, finished.Exception?.GetBaseException().Message); }
			},
			TaskScheduler.Default);

		throw new NotReadyException(root);
	}

	return await started;
}

// инстанс мог умереть (его остановили или он упал) или быть перезапущенным из CLI: в обоих случаях
// выбрасываем клиента и пробуем ещё раз с поднятым заново. Во втором случае инстанс жив, но сессия,
// которую держал прокси, умерла вместе со старым процессом - Serena отвечает на неё `Session not found`
// (см. SessionLostException). Ошибки самой Serena (SerenaException) сюда не попадают - их повторять не нужно.
async Task<JsonNode?> WithReconnect(string root, SerenaClient client, Func<SerenaClient, Task<JsonNode?>> operation, CancellationToken token)
{
	try
	{
		return await operation(client);
	}
	catch (Exception exception) when (IsReconnectable(exception) && !token.IsCancellationRequested)
	{
		log.LogWarning(exception is SessionLostException
			? "сессия инстанса {Root} потеряна - переподключаюсь"
			: "инстанс {Root} не ответил ({Message}) - переподключаюсь", root, exception.Message);
		pool.Evict(root);
		return await operation(await GetReadyAsync(root));
	}
}

static bool IsReconnectable(Exception exception) =>
	exception is HttpRequestException or IOException or TaskCanceledException or SessionLostException;

// --- список tools/list ---

// один снимок на жизнь прокси: список не зависит от корня, а меняется только вместе с Serena.
// Заполняется первым удачным ответом Serena, дальше отвечаем из памяти (решение автора 01.11.2026, #214).
JsonArray? SnapshotTools()
{
	lock (toolsGate) { return toolsSnapshot?.DeepClone() as JsonArray; }
}

void SetToolsSnapshot(JsonNode? tools)
{
	if (tools is not JsonArray array) { return; }

	lock (toolsGate) { toolsSnapshot ??= array.DeepClone() as JsonArray; }
}

// --- инструменты ---

// в каждую схему инструмента добавляем обязательный root: по нему вызов уходит в нужное дерево
// (клиенты делят одну точку входа, поэтому корень приходит именно в вызове; без root прокси отказывает)
static JsonNode WithRootArgument(JsonNode? tools)
{
	if (tools is not JsonArray array) { return new JsonArray(); }

	foreach (var tool in array)
	{
		if (tool?["inputSchema"] is not JsonObject schema) { continue; }

		if (schema["properties"] is not JsonObject properties)
		{
			properties = new JsonObject();
			schema["properties"] = properties;
		}

		properties["root"] = new JsonObject
		{
			["type"] = "string",
			["description"] = "Каталог, в котором выполнять вызов (корень проекта или worktree, не путь к файлу). "
				+ "Обязателен в каждом вызове: без root прокси возвращает ошибку и вызов не выполняет.",
		};
	}

	return array;
}

// Инструмент самого прокси: готовность инстанса для каталога. Клиент определяет доступность сервера по
// tools/list, поэтому «жив, но инстанс ещё поднимается» сообщаем отдельным инструментом, а не ошибкой
// базового запроса (решение автора 01.11.2026, #214).
static JsonNode WithProxyTools(JsonNode? tools)
{
	var array = tools as JsonArray ?? new JsonArray();

	array.Add(new JsonObject
	{
		["name"] = "serena_health",
		["description"] = "Состояние прокси и готовность инстанса Serena для каталога: прокси жив, инстанс "
			+ "готов или ещё поднимается. Вызови, если другой инструмент ответил «повторите вызов».",
		["inputSchema"] = new JsonObject
		{
			["type"] = "object",
			["properties"] = new JsonObject
			{
				["root"] = new JsonObject
				{
					["type"] = "string",
					["description"] = "Каталог (например, worktree). Обязателен: без root прокси возвращает ошибку.",
				},
			},
		},
	});

	return array;
}

// в аргументах-путях есть путь из другого дерева: молча работать не в том каталоге нельзя.
// Возвращает оговорку для агента (её дописываем в ответ инструмента), в лог пишет все чужие пути
string? WarnIfForeignPath(string toolName, JsonObject? arguments, string root)
{
	if (arguments is null) { return null; }

	var sessionKey = SerenaPool.Normalize(root);
	var foreign = new List<string>();
	foreach (var value in arguments.Where(pair => IsPathArgument(pair.Key)).SelectMany(pair => EnumerateStrings(pair.Value)))
	{
		if (!LooksLikePathValue(value) || !LooksLikeAbsolutePath(value)) { continue; }

		try
		{
			if (SerenaPool.Normalize(value).StartsWith(sessionKey, StringComparison.Ordinal)) { continue; }
		}
		catch (ArgumentException) { continue; }
		catch (NotSupportedException) { continue; }

		foreign.Add(value);
	}

	if (foreign.Count == 0) { return null; }

	log.LogWarning("{ToolName}: пути в аргументах вне корня вызова: {Values} (корень {Root})", toolName, string.Join(", ", foreign), root);
	return $"прокси Serena: в аргументах путь из другого дерева ({string.Join(", ", foreign)}), а корень вызова - {root}. "
		+ "Передайте в вызове root с нужным каталогом.";
}

static IEnumerable<string> EnumerateStrings(JsonNode? node)
{
	switch (node)
	{
		case JsonObject jsonObject:
			foreach (var pair in jsonObject)
			{
				foreach (var nested in EnumerateStrings(pair.Value)) { yield return nested; }
			}
			break;

		case JsonArray jsonArray:
			foreach (var item in jsonArray)
			{
				foreach (var nested in EnumerateStrings(item)) { yield return nested; }
			}
			break;

		case JsonValue jsonValue when jsonValue.TryGetValue(out string? text) && text is not null:
			yield return text;
			break;
	}
}

// путь есть только у аргументов-путей: свободный текст (needle, repl, content) не проверяем -
// строка вида «/* … */» начинается с «/» и считалась путём (задача 206)
static bool IsPathArgument(string name) =>
	name is "relative_path" or "path" or "solution_path" or "solution_paths" or "project" or "cwd";

// значение похоже на путь: одна строка, без подстановочных знаков, в пределах длины пути
static bool LooksLikePathValue(string value) =>
	value.Length is > 2 and <= 260
	&& !value.Contains('\n') && !value.Contains('\r')
	&& !value.Contains('*') && !value.Contains('?');

static bool LooksLikeAbsolutePath(string value) =>
	value.Length > 2
	&& (char.IsLetter(value[0]) && value[1] == ':' && (value[2] == '\\' || value[2] == '/')
		|| value[0] == '\\' && value[1] == '\\');

// строковое значение узла или null, если узел не строка: так проверяем целостность аргументов вызова
static string? AsString(JsonNode? node) =>
	node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

// узел в виде текста для сообщения об ошибке аргумента
static string NodeText(JsonNode? node) =>
	node is null ? "нет" : Truncate(node.ToJsonString(), 120);

static string Truncate(string value, int max) =>
	value.Length <= max ? value : value[..max] + "…";

// текст первого текстового блока результата инструмента (остальные - служебные)
static string? FirstText(JsonNode? result)
{
	if (result?["content"] is not JsonArray content) { return null; }

	foreach (var item in content)
	{
		if (item is JsonObject block && block["text"] is JsonValue value && value.TryGetValue(out string? text)) { return text; }
	}

	return null;
}

// оговорку дописываем вторым текстовым блоком ответа: агент читает содержимое результата инструмента
static void AppendWarning(JsonNode response, string warning)
{
	if (response is not JsonObject result) { return; }

	if (result["content"] is not JsonArray content)
	{
		content = new JsonArray();
		result["content"] = content;
	}

	content.Add(new JsonObject { ["type"] = "text", ["text"] = warning });
}

// по логу должно быть видно, чем закончился каждый вызов: раньше ответы не писались вовсе, и «кто
// отказал» (клиент или Serena) разбирали ручным сличением логов (задача 180.3)
void LogToolCall(string sessionId, JsonNode? id, JsonNode? message, JsonObject response)
{
	var toolName = AsString(message?["params"]?["name"]) ?? "(имя не задано)";
	var result = response["result"];
	var isError = result?["isError"]?.GetValue<bool>() ?? false;
	var text = FirstText(result) ?? "(без текста)";

	// отказ аргументов или запроса - поломка вызова, её видно в консоли задачи; отказ поиска и замены
	// данных («Text not found in …») - норма, ему хватает INFO (задача 206)
	var level = isError && IsRequestError(text) ? LogLevel.Error : LogLevel.Information;
	log.Log(level, "[{SessionId}] tools/call {ToolName} id={Id} -> isError={IsError}: {Text}",
		HttpTransport.Session(sessionId), toolName, id?.ToJsonString() ?? "нет", isError, Truncate(text, 200));
}

// канонические имена знакомых опечаток клиента: словарь только по парам, встреченным в логе (задача 206)
static string? CanonicalArgumentName(string name) => name switch
{
	"pattern" => "substring_pattern",
	"file" => "relative_path",
	"context_lines_leading" => "context_lines_before",
	"context_lines_trailing" => "context_lines_after",
	_ => null,
};

// отказ про аргументы или запрос: обязательные и неизвестные параметры, ошибки самого прокси, путь
// вне корня. Отказ поиска и замены данных сюда не входит - это нормальный ответ инструмента (задача 206)
static bool IsRequestError(string text) =>
	text.StartsWith("прокси Serena:", StringComparison.Ordinal)
	|| text.Contains("Required parameter '", StringComparison.Ordinal)
	|| text.Contains("unknown parameter", StringComparison.OrdinalIgnoreCase)
	|| text.Contains("Invalid argument", StringComparison.OrdinalIgnoreCase)
	|| text.Contains("must be >=", StringComparison.Ordinal)
	|| text.Contains("resolves outside the project root", StringComparison.Ordinal);

// --- обработка запросов ---

// tools/list — базовый запрос, по нему клиент решает, что сервер жив. Список берём только у Serena:
// своего таймаута ожидания у прокси нет — первый запрос ждёт подъём инстанса столько, сколько ждёт
// клиент, дальше отвечаем из памяти (решение автора 01.11.2026, #214).
async Task<JsonObject?> HandleListToolsAsync(JsonNode? id, Func<Task<string>> sessionRoot, CancellationToken token)
{
	var snapshot = SnapshotTools();
	if (snapshot is not null)
	{
		return Ok(id, new JsonObject { ["tools"] = WithProxyTools(WithRootArgument(snapshot)) });
	}

	var root = await sessionRoot();
	var client = await pool.GetAsync(root);

	var tools = await WithReconnect(root, client, c => c.ListToolsAsync(token), token);

	SetToolsSnapshot(tools);
	log.LogInformation("tools/list: получен от Serena ({Count} инструментов)", (tools as JsonArray)?.Count ?? 0);

	return Ok(id, new JsonObject { ["tools"] = WithProxyTools(WithRootArgument(tools?.DeepClone())) });
}

// ответ инструмента serena_health: JSON одним текстовым блоком - агент читает состояние, не разбирая логи
JsonObject HealthResult(string root)
{
	var readiness = pool.GetReadiness(root);
	var instance = InstanceManager.Scan(log).FirstOrDefault(candidate =>
		string.Equals(SerenaPool.Normalize(candidate.Root), SerenaPool.Normalize(root), StringComparison.OrdinalIgnoreCase));

	var proxyInfo = new JsonObject
	{
		["pid"] = Environment.ProcessId,
		["version"] = ProxyVersion,
		["transport"] = transport,
	};
	if (transport == "http") { proxyInfo["port"] = port; }

	var payload = new JsonObject
	{
		["proxy"] = proxyInfo,
		["root"] = root,
		["state"] = readiness switch
		{
			SerenaPool.Readiness.Ready => "ready",
			SerenaPool.Readiness.Starting => "starting",
			_ => "absent",
		},
		["instance"] = instance.Pid == 0
			? null
			: new JsonObject
			{
				["port"] = instance.Port,
				["pid"] = instance.Pid,
				["memoryMB"] = instance.MemoryMB,
				["listens"] = instance.Listens,
			},
	};

	return new JsonObject
	{
		["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = payload.ToJsonString() }),
	};
}

async Task<JsonObject?> HandleCallToolAsync(string sessionId, JsonNode? id, JsonNode? message, CancellationToken token)
{
	var parameters = message?["params"];

	// имя, arguments и root приходят от клиента: неверный тип - понятная ошибка прокси, а не «Required
	// parameter is missing» из Serena или -32603 с текстом исключения (задача 180.3)
	if (AsString(parameters?["name"]) is not { Length: > 0 } toolName)
	{
		return Ok(id, ToolError($"прокси Serena: в вызове tools/call не указано имя инструмента (name={NodeText(parameters?["name"])})"));
	}

	var argumentsNode = parameters?["arguments"];
	if (argumentsNode is not null && argumentsNode is not JsonObject)
	{
		return Ok(id, ToolError(
			$"прокси Serena: аргументы вызова {toolName} пришли не объектом ({NodeText(argumentsNode)}) - вызов не отправлен. "
			+ "arguments должен быть JSON-объектом: кавычку внутри строки экранируйте обратным слэшем, "
			+ "сам обратный слэш — двумя; иначе клиент отклонит вызов до прокси."));
	}

	var arguments = argumentsNode?.DeepClone() as JsonObject;

	var rootNode = arguments?["root"];
	if (rootNode is not null && AsString(rootNode) is null)
	{
		return Ok(id, ToolError($"прокси Serena: аргумент root должен быть строкой, а пришёл {NodeText(rootNode)}"));
	}

	var requestedRoot = AsString(rootNode);
	arguments?.Remove("root");

	// имена из чужого словаря: модель берёт их из других инструментов, а Serena отвечает «Required
	// parameter … is missing» или молча теряет аргумент. Переименовываем и говорим об этом (задача 206)
	var renames = new List<string>();
	foreach (var alias in arguments?.Select(pair => pair.Key).ToList() ?? [])
	{
		if (arguments is null || CanonicalArgumentName(alias) is not { } canonical) { continue; }

		var value = arguments[alias];
		arguments.Remove(alias);

		if (arguments.ContainsKey(canonical))
		{
			renames.Add($"{alias} отброшен: {canonical} уже задан");
			continue;
		}

		arguments[canonical] = value;
		renames.Add($"{alias} -> {canonical}");
	}

	string? renameWarning = null;
	if (renames.Count > 0)
	{
		string renamesText = string.Join("; ", renames);
		log.LogWarning("[{SessionId}] tools/call {ToolName} id={Id}: переименованы аргументы: {Renames}",
			HttpTransport.Session(sessionId), toolName, id?.ToJsonString() ?? "нет", renamesText);
		renameWarning = $"прокси Serena: переименованы аргументы вызова ({renamesText}). Передавайте канонические имена.";
	}

	if (string.IsNullOrWhiteSpace(requestedRoot))
	{
		log.LogWarning("[{SessionId}] tools/call {ToolName} id={Id}: root не передан - вызов отклонён",
			HttpTransport.Session(sessionId), toolName, id?.ToJsonString() ?? "нет");

		return Ok(id, ToolError(
			"прокси Serena: параметр root обязателен, но не передан. " +
			"Передайте root=\"D:\\путь\\к\\каталогу\" (корень проекта или worktree, не путь к файлу) " +
			"в каждом вызове инструмента. Без root прокси не выполняет вызовы; " +
			$"корень по умолчанию ({defaultRoot}) не подставляется."));
	}

	var root = requestedRoot;
	var warning = WarnIfForeignPath(toolName, arguments, root);

	// корень пишем всегда: без root вызов уже отклонён, а с root по логу видно, куда он ушёл
	log.LogInformation("[{SessionId}] tools/call {ToolName} id={Id}: корень {Root}",
		HttpTransport.Session(sessionId), toolName, id?.ToJsonString() ?? "нет", root);

	// serena_health - инструмент самого прокси: отвечает всегда, даже когда инстанс ещё поднимается
	if (toolName == HealthToolName) { return Ok(id, HealthResult(root)); }

	var client = await GetReadyAsync(root);
	var result = await WithReconnect(root, client, c => c.CallToolAsync(toolName, arguments, token), token);

	if (result is null)
	{
		return Ok(id, ToolError($"прокси Serena: инструмент {toolName} вернул пустой результат"));
	}

	var response = result.DeepClone();
	if (warning is not null) { AppendWarning(response, warning); }
	if (renameWarning is not null) { AppendWarning(response, renameWarning); }

	return Ok(id, response);
}

// маршрутизация запроса: общая для обоих транспортов. null - отвечать не надо (вызов отменён)
async Task<JsonObject?> RouteAsync(string sessionId, string method, JsonNode? id, JsonNode? message, Func<Task<string>> sessionRoot, CancellationToken token)
{
	JsonObject? response;
	try
	{
		switch (method)
		{
			case "initialize":
				response = Ok(id, new JsonObject
				{
					["protocolVersion"] = message?["params"]?["protocolVersion"]?.GetValue<string>() ?? "2025-06-18",
					["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
					["serverInfo"] = new JsonObject
					{
						["name"] = "serena-proxy",
						["title"] = "Serena MCP (прокси)",
						["version"] = ProxyVersion,
					},
					["instructions"] = ProxyInstructions(),
				});
				break;

			case "ping":
				response = Ok(id, new JsonObject());
				break;

			case "tools/list":
				response = await HandleListToolsAsync(id, sessionRoot, token);
				break;

			case "tools/call":
				response = await HandleCallToolAsync(sessionId, id, message, token);
				break;

			default:
				log.LogInformation("неизвестный метод: {Method}", method);
				response = Fail(id, -32601, $"method not found: {method}");
				break;
		}
	}
	catch (OperationCanceledException) when (token.IsCancellationRequested)
	{
		// отменённому вызову не отвечаем - так же поступает и сама Serena
		log.LogInformation("[{SessionId}] {Method}: вызов отменён - ответ не отправляю", sessionId, method);
		return null;
	}
	catch (NotReadyException exception)
	{
		log.LogWarning("[{SessionId}] {Method}: {Message}", sessionId, method, exception.Message);
		response = method == "tools/call"
			? Ok(id, ToolError(NotReadyText(exception.Root)))
			: Fail(id, -32000, NotReadyText(exception.Root));
	}
	catch (SerenaException exception)
	{
		log.LogWarning("[{SessionId}] {Method}: {Message}", sessionId, method, exception.Message);
		response = method == "tools/call"
			? Ok(id, ToolError($"прокси Serena: {exception.Message}"))
			: Fail(id, -32000, exception.Message);
	}
	catch (Exception exception)
	{
		log.LogWarning("[{SessionId}] {Method}: {Exception}", sessionId, method, exception);
		response = Fail(id, -32603, exception.Message);
	}

	// чем закончился вызов инструмента, видно по логу: имя, id, сессия, isError и начало текста (задача 180.3)
	if (method == "tools/call" && response is not null) { LogToolCall(sessionId, id, message, response); }

	return response;
}

void RouteNotification(string sessionId, string method, JsonNode? message)
{
	switch (method)
	{
		case "notifications/initialized":
			break;

		case "notifications/cancelled":
			var requestId = message?["params"]?["requestId"];
			if (cancellations.Cancel(sessionId, requestId)) { log.LogInformation("[{SessionId}] отмена вызова id={ToJsonString}", sessionId, requestId?.ToJsonString()); }
			else { log.LogInformation("[{SessionId}] отмена: вызов id={ToJsonString} уже не идёт", sessionId, requestId?.ToJsonString()); }
			break;

		case "notifications/roots/list_changed":
			if (transport == "stdio")
			{
				// корни установились или сменились: перечитываем их и прогреваем инстанс заранее
				rootsStale = true;
				log.LogInformation("корни изменились - перечитаю и прогрею инстанс");
				_ = Task.Run(async () =>
				{
					try { await EnsureSessionRootAsync(); }
					catch (Exception exception) { log.LogWarning("прогрев по list_changed: {Message}", exception.Message); }
				});
			}
			else
			{
				// переспросить корни нечем (в POST нет обратного канала) - корень задан при запуске
				log.LogInformation("корни изменились, но в http-режиме корень по умолчанию задаёт запускающий прокси");
			}
			break;

		default:
			log.LogInformation("уведомление без обработки: {Method}", method);
			break;
	}
}

// --- транспорт stdio ---

void StartStdioRequest(string method, JsonNode? id, JsonNode? message)
{
	var tokenSource = cancellations.Start(string.Empty, id);

	_ = Task.Run(async () =>
	{
		try
		{
			var response = await RouteAsync(string.Empty, method, id, message, EnsureSessionRootAsync, tokenSource.Token);
			if (response is not null) { Send(response); }
		}
		finally { cancellations.Finish(string.Empty, id); }
	});
}

async Task RunStdioAsync()
{
	var reader = Task.Run(async () =>
	{
		try
		{
			// клиент может прислать поток UTF-8 с BOM (PS 5.1 при [Console]::OutputEncoding = UTF8): для JSON
			// это мусор в начале строки — снимаем, иначе строка уходит в «<- (не JSON)» и вызов теряется
			while (await Console.In.ReadLineAsync() is { } line) { incoming.Writer.TryWrite(line.TrimStart('\uFEFF')); }
		}
		catch (Exception exception) { log.LogWarning("чтение stdin: {Message}", exception.Message); }
		finally { incoming.Writer.TryComplete(); }
	});

	await foreach (var line in incoming.Reader.ReadAllAsync())
	{
		if (string.IsNullOrWhiteSpace(line)) { continue; }

		JsonNode? message;
		try { message = JsonNode.Parse(line); }
		catch (JsonException) { log.LogInformation("<- (не JSON) {Line}", line); continue; }

		var method = message?["method"]?.GetValue<string>();
		var id = message?["id"];

		if (method is null)
		{
			// ответ клиента на наш запрос (roots/list): отдаём тому, кто его ждёт
			var responseId = id is JsonValue value && value.TryGetValue(out int parsed) ? parsed : (int?)null;
			if (responseId is null) { log.LogInformation("<- (ответ) {Line}", line); continue; }

			TaskCompletionSource<JsonNode?>? waiting;
			lock (clientRequests) { clientRequests.TryGetValue(responseId.Value, out waiting); }

			if (waiting is null) { log.LogInformation("<- (ответ без ожидающего) {Line}", line); continue; }

			log.LogInformation("<- roots/list (id={ResponseId})", responseId);
			waiting.TrySetResult(message);
			continue;
		}

		log.LogInformation("<- {Method} {Line}", method, line);

		if (method.StartsWith("notifications/", StringComparison.Ordinal))
		{
			RouteNotification(string.Empty, method, message);
			continue;
		}

		StartStdioRequest(method, id, message);
	}

	log.LogInformation("=== stop pid={ProcessId}", Environment.ProcessId);
}

// --- запуск ---

if (transport == "http")
{
	// прокси - точка входа и владелец инстансов: закрыли студию (задачу убили) - инстансы умирают вместе с ним
	using var job = TreeJob.TryJoin(null, out var jobError);
	if (job is null) { log.LogWarning("job object не создан ({Error}): инстансы останутся после закрытия студии", jobError); }
	else { log.LogInformation("job object: инстансы Serena будут погашены вместе с прокси"); }

	// контейнер окна держим ради компилятора Roslyn: сборки забирают его туда (задача 204.1)
	using var windowJob = TreeJob.TryHoldNamed(TreeJob.WindowName, out var windowError);
	if (windowJob is null) { log.LogWarning("контейнер окна {Name} не создан ({Error}): компилятор Roslyn переживёт закрытие студии", TreeJob.WindowName, windowError); }
	else { log.LogInformation("контейнер окна {Name}: компилятор Roslyn умирает вместе с окном", TreeJob.WindowName); }

	// штатный выход (Ctrl+C в панели задачи) - гасим свои инстансы сами; жёсткое убийство закрывает job
	Console.CancelKeyPress += (_, args) =>
	{
		args.Cancel = true;
		log.LogInformation("получен Ctrl+C - останавливаюсь");
		pool.StopOwnInstances();
		Environment.Exit(0);
	};
	AppDomain.CurrentDomain.ProcessExit += (_, _) => pool.StopOwnInstances();

	// прогрев: прокси поднялся вместе с окном, значит инстанс корня можно поднимать заранее
	pool.WarmUp(defaultRoot);

	var http = new HttpTransport(
		port,
		ProxyVersion,
		log,
		loggerFactory,
		cancellations,
		(sessionId, method, id, message, token) => RouteAsync(sessionId, method, id, message, () => Task.FromResult(defaultRoot), token),
		RouteNotification);

	http.Listening += StartSelfNudge;
	await http.RunAsync();

	// self-nudge (задача 214.6): клиент Comate подключается при старте окна один раз и после неудачи не
	// повторяет. Если за SelfNudgeWaitMs initialize не пришёл — переключаем url в конфиге окна и через
	// 3 с возвращаем: клиент переподключается к уже живому прокси. Отдельная задача VS Code не нужна.
	void StartSelfNudge()
	{
		if (!selfNudge)
		{
			log.LogInformation("self-nudge: выключен ключом --self-nudge off");
			return;
		}

		_ = Task.Run(async () =>
		{
			var deadline = Environment.TickCount64 + SelfNudgeWaitMs;
			while (Environment.TickCount64 < deadline && !http.ClientInitialized)
			{
				await Task.Delay(100);
			}

			if (http.ClientInitialized)
			{
				log.LogInformation("self-nudge: клиент пришёл за {ElapsedMs} мс — конфиг не трогаю", SelfNudgeWaitMs - (int)(deadline - Environment.TickCount64));
				return;
			}

			log.LogInformation("self-nudge: initialize не пришёл за {WaitMs} мс — переключаю url в конфиге окна", SelfNudgeWaitMs);
			ComateNudge.RunSelf(defaultRoot, port, log);
		});
	}
}
else
{
	await RunStdioAsync();
}

return 0;

/// <summary>
/// Инстанс Serena не успел подняться за отведённое время: отвечаем «повторите вызов», а не держим
/// клиента до его таймаута (задача 151.6).
/// </summary>
sealed class NotReadyException : Exception
{
	public NotReadyException(string root) : base($"инстанс {root} ещё поднимается") => Root = root;

	public string Root { get; }
}

/// <summary>
/// Корень репозитория ищем вверх от каталога сборки: нужен, чтобы найти сервер клона и логи.
/// </summary>
static class RepoLayout
{
	public static string? FindRepoRoot()
	{
		var directory = AppContext.BaseDirectory;

		for (var level = 0; level < 10; level++)
		{
			if (directory is null) { return null; }
			if (File.Exists(Path.Combine(directory, "Tools", "serena-proxy", "serena-proxy.csproj"))) { return directory; }

			directory = Path.GetDirectoryName(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
		}

		return null;
	}
}
