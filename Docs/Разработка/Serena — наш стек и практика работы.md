# Serena — наш стек и практика работы

Назначение: как устроен наш стек Serena, чем клон `Serena.DotNet` отличается от снятого `oraios/serena`
и что из этого следует для работы агента. Сверить при изменении клона, прокси или конфига MCP.
Дата сверки: 16.10.2026 (по коду `Tools/serena-dotnet/upstream/src`, коду `Tools/serena-proxy` и пробам).

## Состав стека

| Компонент | Что это | Где |
|---|---|---|
| Клиент | Comate: MCP-сервер `serena` по `streamableHttp` | `.comate/mcp.json` (`http://localhost:9181/mcp`) |
| Прокси | точка входа: пул инстансов по каталогу, подстановка `root`, кэш `tools/list`, переподключение | `Tools/serena-proxy` |
| Бэкенд | клон `Serena.DotNet` — дефолт с 14.10.2026 (заменил `oraios`, Python) | `Tools/serena-dotnet` (`upstream/src`) |

Корень вызова: аргумент `root` в вызове инструмента, иначе корень по умолчанию (в http-режиме он задан
при запуске прокси). Правила работы с корнями и worktree — `AGENTS.md`, раздел «Работа над задачей».

## Диагностика: кто отказал

| Что смотреть | Что там видно |
|---|---|
| `Tools/serena-proxy/.out/serena-proxy.log` | **каждое** тело запроса клиента (`<- [сессия] tools/call {…}`); корень каждого вызова (`tools/call <имя> id=<id>: корень <путь>` — виден и корень по умолчанию); чем закончился вызов (`… -> isError=<bool>: <начало текста>`); старт и остановка прокси, предупреждения |
| `Tools/serena-proxy/bin/<конфиг>/net10.0/instances/serena-<порт>.err.log` | ошибки инструментов клона со стеком (`Tool replace_content failed` + сообщение), старт language server |

**Признак клиентского отказа:** в логе прокси нет строки `tools/call` с этим payload-ом — вызов не уходил.
Так приходит «parameter 'server_name' is required» (`server_name` — параметр клиентской функции
`UseMcpTool`; в MCP-протоколе и в нашем коде такого поля нет) и **потеря аргумента `root`**: клиент
роняет поле, прокси берёт корень по умолчанию, правка молча уходит в чужое дерево. Признак потери —
в логе у вызова нет `root` в теле, хотя агент его передавал; чем закончился каждый вызов, видно там же
(`-> isError=…`), а «корень <путь>» печатается для **каждого** вызова, в том числе взятого по умолчанию.

## Чем клон отличается от `oraios` (проверено 15.10.2026)

### Инструменты

- **`replace_in_files` есть** (`src/Serena.Core/Tools/ReplaceInFilesTool.cs`, регистрация в
  `src/Serena.Mcp/Program.cs`): правка одного блока в N файлах с гардом `expected_count`, `dry_run` и
  фильтрами глобов.
- Символьная модель — C# (Roslyn): `find_symbol`, `find_referencing_symbols`, `get_symbols_overview`,
  `rename_symbol`, `safe_delete_symbol`. Символов YAML нет — YAML-файлы читаются как текст.

### `replace_content`

- Режимы `literal` и `regex`. `mode` объявлен обязательным в схеме, но в коде читается
  `GetOptional(arguments, "mode", "literal")` (`CodeEditorTools.cs`, `ReplaceInFilesTool.cs`) — фактически
  не обязателен.
- **EOL:** `TextReplacementHelper.NormalizeLineEndings` приводит EOL текста к EOL файла — в `literal` и для
  `needle`, и для `repl`; в `regex` — только для `repl`. Поэтому в CRLF-файле одиночный `\n` в многострочном
  literal-`needle` матчится и лишних пустых строк не появляется; в многострочном **regex**-`needle` по
  CRLF-файлу нужен `\r?\n` (иначе `\r` остаётся неучтённым).
- **Ссылки на группы:** `NormalizeBackreferences` переводит `$!N` → `$N`, дальше работает .NET `Regex.Replace` —
  применимы обе записи.
- **Поиск:** `RegexOptions.Singleline` + `Multiline` (DOTALL включён: `.*` захватывает весь остаток файла),
  таймаут 10 с. Движок .NET, не Python: синтаксис и ошибки другие (например `Nested quantifier` на `{`).
- **Число совпадений:** `count == 0` → «Text not found in {путь}» (literal) или «Pattern not found in
  {путь}: {needle}» (regex); `count > 1` без `allow_multiple_occurrences` → «Text matches {N} occurrences
  in {путь}, but allow_multiple_occurrences is false.» Шаблон `[\s\S]*` даёт **два** совпадения (полное и
  пустое в конце), поэтому для перезаписи файла целиком его якорят на первый заголовок.
- Пропущенный обязательный параметр: «Required parameter 'X' is missing.» (например, `relative_path`).
- Неизвестный параметр: строгая проверка на MCP-границе клона (`SerenaMcpToolBridge`) отвечает
  «Error: unknown parameter(s) 'X'. Known: …» с `isError`; раньше такой аргумент молча игнорировался.
  Прокси переименовывает известные алиасы клиента (`pattern`, `file`, `context_lines_leading/trailing`)
  до отправки.

### Прочее

- Перезапуск инстанса (`serena-proxy restart` из CLI) убивает сессию прокси: первый вызов со старым
  `Mcp-Session-Id` получает `Session not found`, дальше прокси переподключается сам
  (`SerenaClient.IsSessionLost` → `WithReconnect`).
- `Partial` — это «Roslyn не загрузил проект», а не «есть советы NuGet»: состояние ставится только по
  ошибке загрузки проекта (`MessageType.Error`, `LspClient.GetProjectLoadFailures`), «тишина» Roslyn
  неполнотой больше не считается.
- Диагностика в несобранном дереве (ложные `CS0246` до сборки) клоном не перепроверена.
- Потеря сессии клиент ↔ прокси («MCP Server serena 未连接» при живом порту `9181`) не перепроверена.

## Конфигурация и статус клона

- Клон вендорен в `Tools/serena-dotnet/upstream/` **без патчей** (`UPSTREAM.md`: пин upstream, список наших
  файлов, ручное обновление утилитой `UpdateUpstream`; `patches/` убран решением автора, PR в upstream
  не отправляем).
- Scope C#-модели — `SERENA_CSHARP_SOLUTIONS`; без него клон открывает все решения и упирается в порог
  «2 решения / 50 проектов» (обход диска сырой, `.gitignore` не чтится).
- MCP у клона — HTTP (202/SSE). Прокси — владелец инстансов (`InstanceManager`, скан процессов через WMI);
  отдельной утилиты `Tools/serena-server` больше нет, её команды перешли в CLI прокси. Кэш `tools/list`
  прокси — по бэкенду (`tools-<бэкенд>.json`).
- `oraios/serena` удалён автором 14.10.2026 — дефолтный бэкенд прокси — клон (перезапуск задачи прокси — шаг автора).

## Практика правок

| Ситуация | Что делать |
|---|---|
| Длинный или сложный `needle`/`repl` | короткие literal-правки по одному месту; при отказе клиента — сократить payload либо править скриптом с гардом (`.ps1` в `Temp\`: `[IO.File]::ReadAllText` → проверка «ровно 1 совпадение якоря, иначе abort» → `String.Replace` → `WriteAllText` с исходным BOM) |
| Файл, который правит автор | перечитать перед правкой; при «stale context» — перечитать, сверить изменения и применить только своё |
| `Write` после правки Serena | отбивается «stale context»: перезаписывать самой Serena (`replace_content` с якорем на первый заголовок) либо `Delete` + `Write` |
| Массовая правка одного блока в N файлах | `replace_in_files` с гардом `expected_count` и `dry_run`; проверяемый скрипт в `Temp\` с гардом — если инструмент недоступен (пересборка клона) |
| Файлы с кириллицей в пути и тексте | править Serena или `Edit`, не PowerShell (`Get-Content`/`Set-Content` портят кодировку) |
| Serena «не подключена» | работать fallback-ом (скрипт/`Edit`), вернуться после проверки дешёвым вызовом (`list_memories`) |
| Отказ клиента на крупном payload-е (Parameter arguments must be valid JSON format, parameter 'server_name' is required) | не подбирать экранирование: сократить payload или править скриптом с гардом; сначала проверить по логу прокси, что вызов не уходил |
| Дорогое чтение (`Read`/`Grep`/`Glob` подставляют `AGENTS.md` в контекст) | читать и искать через Serena или `Bash` (`Get-Content`, `Select-String`) |

Обязательные правила поведения — `AGENTS.md` («Правила навигации по коду», «Работа над задачей»); здесь
только факты о стеке, чтобы не дублировать правила.

## Ссылки

- `Tools/serena-proxy/README.md` — устройство прокси, команды, оговорки.
- `Tools/serena-dotnet/UPSTREAM.md` — пин upstream и список наших файлов.
