# Tools — инструменты агента

Каталог постоянных инструментов. **Прежде чем писать новый скрипт — прочитать этот раздел:** для
сборки, тестов, переводов строк и ссылок инструмент уже есть. Временные файлы —
в `Temp/`, в git не идут (`AGENTS.md`, «Работа над задачей»). Стандарт разработки —
`Docs/Разработка/Стандарт разработки инструментов (Tools).md`.

Все C#-инструменты запускаются своим `run.cmd` (он идёт через `Tools/tool-run`: проверка свежести,
сборка при отставании). `Tools/dotnet-build` на проект под `Tools/` отказывает с кодом `2` и называет
`run.cmd` инструмента.

| Инструмент | Что делает |
|---|---|
| [md](md/README.md) | markdown-документация: `links` — битые относительные ссылки на `.md` и `%20` в путях (`check`, `fix`). |
| [uml](uml/README.md) | схемы PlantUML: `ensure` — скачать закреплённую native-сборку и сверить SHA-256, `render` — `.puml` → `.svg`/`.png`, `check` — синтаксис; граница с Mermaid — `AGENTS.md`. |
| [text](text/README.md) | один вход для текстовых инструментов: `run.cmd <eol\|bom\|decode\|suspect> [аргументы]` — передаёт вызов `text-eol`, `ps-utf8-bom`, `console-utf8`. |
| [dotnet-build](dotnet-build/README.md) | сборка и тесты решения (C#): `run.cmd build [<цель>…]`, `run.cmd test <цель>`, `run.cmd all [-Only …]`; длинные имена и прежние PS-имена (`-Filter`, `-NoBuildRefs`) эквивалентны. |
| [check](check/README.md) | проверки правил одной командой: `run.cmd [--changed] [--base dev] [--tools]` — `git diff --check`, ссылки (`md links`), переводы строк (`text-eol --check`), уведомления о лицензиях (`THIRD-PARTY-NOTICES.md`), свежесть инструментов; код 1 при находке. |
| [export-github](export-github/README.md) | чистый публичный экспорт: `run.cmd --ref main` — по умолчанию в `<репозиторий> export-to-github` рядом с основным деревом, `--out` переопределяет; клон ref без истории, фильтр по `manifest.json`, пустые `Issues/`, один начальный коммит, проверки и отчёт; push не выполняет. |
| [status](status/README.md) | состояние одной командой: `run.cmd [--json] [--base dev]` — задачи и счётчик (`issues status --json`), деревья и Serena (`worktree status --json`), предупреждения (отставшие деревья, `Temp`, счётчик, задачи без коммитов). |
| [ctx](ctx/README.md) | замер постоянного контекста агента: `run.cmd [--json] [--check --budget N]` — байты и ~токены `AGENTS.md`, `.comate/rules/*.mdr`, `Skills/*/SKILL.md`, `MEMORY.md`, поиск дублей строк между ними. |
| [text-eol](text-eol/README.md) | приведение переводов строк к одному виду: `run.cmd <файл\|каталог> […] [-Eol crlf\|lf] [-List] [-Check]`; служебные каталоги и бинарные файлы пропускаются, кодировка и BOM сохраняются. |
| [ps-utf8-bom](ps-utf8-bom/README.md) | перезапись файла в UTF-8 с BOM (PowerShell 5.1 иначе читает `.ps1` как ANSI). |
| [play-done](play-done/README.md) | звук завершения ответа (NAudio). |
| [issues](issues/README.md) | задачи `Issues/`: `counter`, `find`, `show`, `status`, `move`, `review`, `resume`, `index`, `mcp`, `ui`; шаги — `Skills/issues/SKILL.md`. |
| [tool-run](tool-run/README.md) | запускатор инструментов: инструмент по имени, каталогу, `.csproj` или `.exe`; свежесть по `mtime`, замыканию `ProjectReference`, `Content` с `CopyToOutputDirectory` и `<ToolDependency>`, сборка при отставании; через него — все C#-инструменты, включая `serena-proxy`. |
| [worktree](worktree/README.md) | рабочие деревья задач: `status`, `start`, `sync`, `merge`/`accept`, `close`, `path`; шаги — `Skills/worktree/SKILL.md`. |
| [serena-proxy](serena-proxy/README.md) | прокси MCP к Serena: пул инстансов по `root`, прогрев, `GET /health` и инструмент `serena_health`, команды `status`/`ensure`/`stop`/`prune`. |
| [serena-dotnet](serena-dotnet/README.md) | вендорный клон Serena.DotNet — бэкенд прокси (Roslyn LS, C#); обновление `upstream/` — ручная утилита `UpdateUpstream`. |
| [fetch-source](fetch-source/README.md) | загрузка первоисточников с корректной кодировкой: `run.cmd <url>…` — gzip/deflate, определение кодировки по `meta` и профилям языков (`UTF.Unknown`), `.out` + короткий хеш URL, `--charset`, `--profile`, `--raw`, `--html`; пометка `[!] encoding guessed` — кодировка подобрана, а не подтверждена. |
| [console-utf8](console-utf8/README.md) | запуск команд с кириллицей: stdout/stderr в UTF-8-файлы, `@<файл>` — командная строка из файла, `decode` — перекодировать файл, `suspect <файл>` — найти строки с признаками порчи кодировки (CJK, рамки CP866, `U+FFFD`), код 1 при находках. |

Навыки агента — `Skills/` (`issues`, `worktree`, `code-navigation`, `build`, `subagent-review-loop`,
`analysis-diagnostics`, `analysis-presentation`, `release`, `ux-best-practices`), у каждого указатель
в `.comate/skills/`; инварианты — `AGENTS.md`.
