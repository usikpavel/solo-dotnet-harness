# issues

Задачи `Issues/`: счётчик номеров, очереди, поиск и чтение задач по номеру. Инструмент — глобальный
.NET tool `IssuesMcp` из NuGet; `run.cmd` в этом каталоге — тонкая обёртка.

## Установка и обновление

```cmd
dotnet tool install -g IssuesMcp --version 0.1.0
dotnet tool update -g IssuesMcp
```

Проверка: `issues --version`. Исходники и полная документация — [usikpavel/issues-mcp](https://github.com/usikpavel/issues-mcp).

## Обёртка

`run.cmd` ставит `ISSUES_REPO` в корень этого репозитория и вызывает `issues %*`. Глобальный инструмент
запускается из `%USERPROFILE%\.dotnet\tools`, а задачи лежат в репозитории — переменная задаёт корень.

```cmd
Tools\issues\run.cmd show 61
Tools\issues\run.cmd status --strict
Tools\issues\run.cmd ui --port 9181
Tools\issues\run.cmd mcp
```

Команды (`counter`, `find`, `show`, `status`, `move`, `review`, `resume`, `index`, `mcp`, `ui`) и
опции — в публичном README. Шаги и инварианты — `Skills/issues/SKILL.md`, `AGENTS.md`.

## Порты

`ui` — 9181 (`ports.issuesUi` в `.solodotnetharness/harness.json`), MCP-сервер по HTTP — `mcp --http --port 9180`,
прокси Serena — 9182. Смена портов — `.solodotnetharness/harness.json` + `.vscode/tasks.json` + `.comate/mcp.json`,
проверка — `Tools\check`, шаг `ports`.

## Для разработки инструмента

Исходников здесь больше нет: код, тесты и релизы — в публичном репозитории `issues-mcp`. Правка
инструмента — задача в том репозитории, затем новая версия в NuGet и `dotnet tool update -g IssuesMcp`.
