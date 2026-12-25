# issues

Задачи `Issues/`: счётчик номеров, очереди, поиск и чтение задач по номеру. Инструмент — глобальный
.NET tool `IssuesMcp` из NuGet; `run.cmd` в этом каталоге — тонкая обёртка.

## Установка и обновление

```cmd
dotnet tool install -g IssuesMcp --version 0.1.0
dotnet tool update -g IssuesMcp
```

Проверка: `issues --version`. Исходники и полная документация — [usikpavel/issues-mcp](https://github.com/usikpavel/issues-mcp).

Пока работает долгоживущий процесс инструмента — просмотр задач (`issues ui`, в том числе задача VS Code
«Просмотр задач») или MCP-сервер (`issues mcp`, `issues mcp --http`), — пакет в
`%USERPROFILE%\.dotnet\tools\.store` занят, и `dotnet tool update -g IssuesMcp` падает с
`Access to the path ... is denied`. Перед обновлением остановите такие процессы (закройте задачу или
снимите их: `Get-Process issues -ErrorAction SilentlyContinue | Stop-Process -Force`), после — запустите
снова. Короткие команды (`show`, `status`, `move` и другие) просто дождитесь: пока они идут, обновлять
не нужно.

## Обёртка

`run.cmd` ставит `ISSUES_REPO` в корень этого репозитория и вызывает `issues %*`. Глобальный инструмент
запускается из `%USERPROFILE%\.dotnet\tools`, а задачи лежат в репозитории — переменная задаёт корень.

```cmd
Tools\issues\run.cmd show 61
Tools\issues\run.cmd status --strict
Tools\issues\run.cmd cleanup --dry-run
Tools\issues\run.cmd ui --port 9181
Tools\issues\run.cmd mcp
```

Команды (`counter`, `find`, `show`, `status`, `move`, `review`, `cleanup`, `resume`, `index`, `mcp`,
`ui`) и опции — в публичном README. Шаги и инварианты — `Skills/issues/SKILL.md`, `AGENTS.md`.

## Ветка

База задач — поле `baseBranch` в `.solodotnetharness/harness.json`; нет поля — `dev`. От неё зависят
`status`, `review`, `resume` и команды `counter`: счётчик меняется в основном дереве на этой ветке.
Ключ `--base` (где он есть у команды) перекрывает настройку.

## Очистка пустых каталогов

`git mv` не удаляет опустевший каталог задачи. После переноса последнего файла `move`, `review`,
`worktree start` и `accept --done` убирают пустые числовые каталоги задач (`NNN`, `NNN.M`) во всех
очередях дерева; каталоги с файлами (вложения, материалы) и каталоги очередей не трогаются.
Накопленные остатки убирает `issues cleanup [--tree <дерево>] [--dry-run]`: без `--tree` — основное
дерево, `--dry-run` только показывает список.

## Порты

`ui` — 9181 (`ports.issuesUi` в `.solodotnetharness/harness.json`), MCP-сервер по HTTP — `mcp --http --port 9180`,
прокси Serena — 9182. Смена портов — `.solodotnetharness/harness.json` + `.vscode/tasks.json` + `.comate/mcp.json`,
проверка — `Tools\check`, шаг `ports`.

## Для разработки инструмента

Исходников здесь больше нет: код, тесты и релизы — в публичном репозитории `issues-mcp`. Правка
инструмента — задача в том репозитории, затем новая версия в NuGet и `dotnet tool update -g IssuesMcp`.
