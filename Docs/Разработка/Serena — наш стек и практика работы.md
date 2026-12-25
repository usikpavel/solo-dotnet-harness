# Serena — наш стек и практика работы

Назначение: как устроен наш стек Serena, что делает прокси и что из этого следует для работы агента.
Дата сверки: 08.12.2026 (пакет `SerenaMcpProxy` 0.1.3, бэкенд `Serena.DotNet` 0.7.2).

## Состав стека

| Компонент | Что это | Где |
|---|---|---|
| Клиент | Comate: MCP-сервер `serena` по `streamableHttp` | `.comate/mcp.json` (`http://localhost:9182/mcp`) |
| Прокси | точка входа: пул инстансов по каталогу, `root`, кэш `tools/list`, переподключение | глобальный пакет `SerenaMcpProxy`, обёртка `Tools/serena-proxy/run.cmd` |
| Бэкенд | `Serena.DotNet` 0.7.2 — C#/Roslyn, встроен в пакет | исходники — в публичном репозитории пакета (ссылка на [странице NuGet](https://www.nuget.org/packages/SerenaMcpProxy)) |

Один прокси обслуживает много корней (`root`) одного проекта, включая рабочие деревья задачи.
**`root` обязателен в каждом `tools/call`** — это ключ инстанса, а не настройка на проект. У каждого
проекта свой порт прокси; отдельный прокси на каждое дерево не нужен.

## Диагностика: кто отказал

| Что смотреть | Что там видно |
|---|---|
| `%LOCALAPPDATA%\serena-mcp-proxy\logs` (или `SERENA_PROXY_LOG`) | каждое тело запроса клиента, корень вызова, результат (`isError`), старт/остановка, предупреждения |
| `%LOCALAPPDATA%\serena-mcp-proxy\logs\instances` | ошибки инструментов бэкенда со стеком, старт language server |

Признак клиентского отказа: в логе прокси нет строки `tools/call` с этим payload — вызов не уходил. Так
приходит «parameter 'server_name' is required» (параметр клиентской функции `UseMcpTool`, не MCP) и
потеря `root`. Если строка есть, а `isError=true` — разбирайте текст: это прокси или Serena.

## Что есть в бэкенде

- **C# / Roslyn**: `find_symbol`, `find_referencing_symbols`, `get_symbols_overview`, `rename_symbol`,
  `safe_delete_symbol`; YAML-файлы читаются как текст.
- **Навигация и диагностика**: `get_file_diagnostics` (pull diagnostics + warming),
  `find_declaration`, `get_diagnostics_for_symbol`.
- **Массовая правка**: `replace_in_files` с `expected_count`, `dry_run`, `occurrence_ids`; upstream
  `apply_edits` и `find_occurrences` тоже доступны.
- **HTTP-транспорт** — отличие от upstream: общий инстанс для нескольких агентов.
- **`Partial`** — Roslyn не загрузил проект, а не «есть советы NuGet».

Точные схемы и поведение — в README пакета и его публичном репозитории.

## Конфигурация

- **Scope C#** — `--solution` у прокси (необязательно) или `SERENA_CSHARP_SOLUTIONS`; без scope бэкенд
  сам находит решения.
- **Логи** — `%LOCALAPPDATA%\serena-mcp-proxy\logs`; `SERENA_PROXY_LOG` переопределяет лог прокси.
- **Обновление** — сначала погасить прокси и инстансы (`serena-mcp-proxy stop --all`, остановить
  процесс прокси), затем `dotnet tool update -g SerenaMcpProxy`, затем поднять прокси снова. Порядок и
  команды — `Tools/serena-proxy/README.md`, «Установка и обновление».

## Практика правок

| Ситуация | Что делать |
|---|---|
| Длинный или сложный `needle`/`repl` | короткие literal-правки по одному месту; при отказе клиента — сократить payload либо править скриптом с гардом в `Temp\` |
| Файл, который правит автор | перечитать перед правкой; при «stale context» — применить только своё |
| `Write` после правки Serena | отбивается «stale context»: перезаписывать Serena (`replace_content` с якорем) либо `Delete` + `Write` |
| Массовая правка одного блока в N файлах | `replace_in_files` с `expected_count` и `dry_run`; проверяемый скрипт в `Temp\` — если инструмент недоступен |
| Файлы с кириллицей в пути и тексте | править Serena или `Edit`, не PowerShell (`Get-Content`/`Set-Content` портят кодировку) |
| Serena «не подключена» | работать fallback-ом (скрипт/`Edit`), вернуться после проверки дешёвым вызовом (`list_memories`) |
| Отказ на крупном payload | сначала проверить по логу прокси (`SERENA_PROXY_LOG`): нет строки `<- [...] tools/call` — отказ клиента, не подбирать экранирование (сократить payload или править скриптом с гардом); строка есть — вызов дошёл, например `apply_edits` без `root`: добавить `root` и повторить, пакет не дробить |
| Дорогое чтение | читать и искать через Serena или `Bash` |

Обязательные правила поведения — `AGENTS.md`; здесь только факты о стеке.

## Ссылки

- [Tools/serena-proxy/README.md](../../Tools/serena-proxy/README.md) — обёртка, установка, команды.
- Исходники и `UPSTREAM.md` — по ссылке со [страницы пакета](https://www.nuget.org/packages/SerenaMcpProxy).
- [SerenaMcpProxy на NuGet](https://www.nuget.org/packages/SerenaMcpProxy).
