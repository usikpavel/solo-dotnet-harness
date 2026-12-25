# check

Проверки правил репозитория одной командой: пробелы в диффе, ссылки в markdown, переводы строк,
frontmatter skills, уведомления о лицензиях, порты из `.solodotnetharness/harness.json`, свежесть бинарников
инструментов.

## Зачем

Проверки уже были (`md links`, `text-eol`), но каждая — отдельный
запуск, и агент вспоминал про них по памяти. `check` прогоняет все и возвращает один код: `0` — чисто,
`1` — есть находки.

## Запуск

```cmd
Tools\check\run.cmd
Tools\check\run.cmd --changed
Tools\check\run.cmd --changed --base dev
Tools\check\run.cmd --log Temp\check.log --log-level Debug
```

### Кириллица в агенте Comate

Comate декодирует stdout дочернего процесса как GBK и обрывает вывод на первой кириллице
(`Tools/console-utf8/README.md`). В агенте запускай проверки через
`Tools\console-utf8\run.cmd Tools\check\run.cmd` и читай `.out/stdout.txt`; в обычной консоли
вывод полный.

| Ключ | Что делает |
|---|---|
| `--repo <путь>` | корень репозитория (по умолчанию — вверх от каталога exe до `AGENTS.md`) |
| `--base <ветка>`, `-b` | база для `--changed` и шага `review` (по умолчанию — `baseBranch` из `harness.json`, иначе `dev`) |
| `--log <файл>` | писать шаги проверок в лог (UTF-8) |
| `--log-level <уровень>` | `Trace`, `Debug`, `Information`, `Warning`, `Error` (по умолчанию `Information`) |
| `--changed` | переводы строк проверять только в изменённых файлах (коммиты ветки, рабочая копия, неотслеживаемые) |

`--base` — разовое переопределение; по умолчанию ветка берётся из поля `baseBranch` в
`.solodotnetharness/harness.json`, иначе `dev`.

Все шаги идут по корню `--repo`: под-инструменты запускаются из каталога этого репозитория, а перед
проверками шаг `build` проверяет, что они запускаются: `run.cmd` каждого инструмента с `--help`.
Свои C#-инструменты при этом собираются (`md`, `text-eol` — тонкие обёртки над глобальным `textkit`,
как `issues` над `IssuesMcp`: у них проверяется установленный инструмент, собирать нечего).

## Что проверяется

| Проверка | Инструмент | `--changed` |
|---|---|---|
| запуск инструментов (шаг `build`) | `run.cmd` каждого инструмента с `--help`: сборка своих C#-инструментов и проверка глобальных (`textkit`, `issues`) | всегда |
| пробелы в диффе | `git diff --check` | всегда по диффу |
| ссылки в markdown | `Tools\md links check` | не ограничивается (идёт по репозиторию) |
| переводы строк | `Tools\text-eol --check` по `AGENTS.md`, `MEMORY.md`, `Docs`, `Tools`, `Skills`, `Issues`, `.comate` | да: только текстовые изменённые файлы |
| frontmatter skills | `SkillFrontmatterCheck` (встроенная) | не ограничивается |
| язык скриптов | `ScriptLanguageCheck` (встроенная) | не ограничивается |
| уведомления о лицензиях | `LicenseNoticesCheck` (встроенная) | не ограничивается |
| порты проекта | `PortsCheck` (встроенная): `ports` из `.solodotnetharness/harness.json`; `.comate/mcp.json` и `.vscode/tasks.json` совпадают, диапазон 9100–9199, `serenaFirst` = `serenaProxy`+1 | не ограничивается |
| сдача в Review | `Tools\issues status --strict` | не ограничивается |
| свежесть бинарников | `Tools\tool-run --check` по каждому инструменту | предупреждение, не ошибка |

frontmatter skills: `name` должен совпадать с каталогом, `description` обязателен; `: ` в inline-значении
запрещён — только блок `>-`. Каталоги с точкой (`.system`) не проверяются, как и в Comate.

Язык скриптов: под `Tools/` `.ps1`, `.psm1`, `.cmd` (кроме `run.cmd`), `.bat`, `.py`, `.sh` — ошибка:
тест инструмента — TUnit-проект `<Имя>.Tests`, разовый скрипт — C#.

Уведомления о лицензиях: `THIRD-PARTY-NOTICES.md` должен существовать; каждый прямой
`PackageReference` и каждый пакет из `project.assets.json` должен быть в его таблице. `project.assets.json`
появляется после сборки — шаг `build` собирает инструменты до проверки.

Если у проверки нет каталога `Tools/<имя>/run.cmd`, она не падает, а пишет `инструмент не установлен`:
состав инструментов у репозиториев разный.

## Коды возврата

| Код | Значение |
|---|---|
| `0` | все проверки прошли |
| `1` | есть находки (что именно — в строке `FAIL`) или проверка не запустилась |

## Проверка

```cmd
Tools\check\run.cmd
Tools\check\Check.Tests\run.cmd
```

Устройство: `Check/Features/Run/` — запуск и сводка (`CheckRunner`), изменённые файлы (`GitChanges`),
печать (`CheckPrinter`).
