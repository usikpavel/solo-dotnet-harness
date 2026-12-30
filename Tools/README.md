# Tools — инструменты агента

Каталог постоянных инструментов. **Прежде чем писать новый скрипт — прочитать этот раздел:** для
сборки, тестов, переводов строк и ссылок инструмент уже есть. Временные файлы —
в `Temp/`, в git не идут (`AGENTS.md`, «Работа над задачей»). Стандарт разработки —
`Docs/Разработка/Стандарт разработки инструментов (Tools).md`.

Все C#-инструменты запускаются своим `run.cmd` (он идёт через `Tools/tool-run`: проверка свежести,
сборка при отставании). `Tools/dotnet-build` на проект под `Tools/` отказывает с кодом `2` и называет
`run.cmd` инструмента. Текстовые утилиты (`md`, `text`, `text-eol`, `ps-utf8-bom`, `console-utf8`,
`fetch-source`) — тонкие обёртки над глобальным .NET tool `TextKit`, как `issues` и `worktree`.

| Инструмент | Что делает |
|---|---|
| [md](md/README.md) | markdown-документация: `links` — битые относительные ссылки на `.md` и `%20` в путях (`check`, `fix`); обёртка над `textkit md` — корень дерева и архивные каталоги задаёт сама. |
| [uml](uml/README.md) | схемы PlantUML: `ensure` — скачать закреплённую native-сборку и сверить SHA-256, `render` — `.puml` → `.svg`/`.png`, `check` — синтаксис; граница с Mermaid — `AGENTS.md`. |
| [text](text/README.md) | текстовые утилиты: глобальный .NET tool `TextKit` из NuGet, `run.cmd` — обёртка с подкомандами `eol`, `bom`, `decode`, `suspect`, `run`, `md`, `fetch`; соглашения харнесса (`--root`, `.out`) передаёт обёртка. |
| [dotnet-build](dotnet-build/README.md) | сборка и тесты решения (C#): `run.cmd build [<цель>…]`, `run.cmd test <цель>`, `run.cmd all [-Only …]`; длинные имена и прежние PS-имена (`-Filter`, `-NoBuildRefs`) эквивалентны. |
| [check](check/README.md) | проверки правил одной командой: `run.cmd [--changed] [--base <ветка>] [--tools]` — `git diff --check`, ссылки (`md links`), переводы строк (`text-eol --check`), уведомления о лицензиях (`THIRD-PARTY-NOTICES.md`), свежесть инструментов; код 1 при находке. |
| [crosslinks](crosslinks/README.md) | кросс-ссылки публичных README: пары из реестра, плашки с актуальной версией, обратные строки «Used by»; блокирует публикацию при находках. |
| [status](status/README.md) | состояние одной командой: `run.cmd [--json] [--base <ветка>]` — задачи и счётчик (`issues status --json`), деревья и Serena (`worktree status --json`), предупреждения (отставшие деревья, `Temp`, счётчик, задачи без коммитов). |
| [ctx](ctx/README.md) | замер постоянного контекста агента: `run.cmd [--json] [--check --budget N]` — байты и ~токены `AGENTS.md`, `.comate/rules/*.mdr`, `Skills/*/SKILL.md`, `MEMORY.md`, поиск дублей строк между ними. |
| [text-eol](text-eol/README.md) | приведение переводов строк к одному виду: `run.cmd <файл\|каталог> […] [-Eol crlf\|lf] [-List] [-Check]`; служебные каталоги и бинарные файлы пропускаются, кодировка и BOM сохраняются; обёртка над `textkit eol`. |
| [ps-utf8-bom](ps-utf8-bom/README.md) | перезапись файла в UTF-8 с BOM (PowerShell 5.1 иначе читает `.ps1` как ANSI); обёртка над `textkit bom`. |
| [play-done](play-done/README.md) | звук завершения ответа: Stop-хук Comate (`--hook`), ручной запуск и «без звука» (NAudio). |
| [issues](issues/README.md) | задачи `Issues/`: глобальный .NET tool `IssuesMcp` из NuGet, `run.cmd` — обёртка с `ISSUES_REPO`; команды `counter`, `find`, `show`, `status`, `move`, `review`, `resume`, `index`, `mcp`, `ui`; шаги — `Skills/issues/SKILL.md`. |
| [sshjobs](sshjobs/README.md) | SSH-задачи и история: MCP + веб-панель; глобальный .NET tool `SshJobs` из NuGet, `run.cmd` — обёртка с путями проекта; `ssh_exec`/`ssh_start`/`ssh_tail`; backend — Linux (bash) и Windows (PowerShell). |
| [tool-run](tool-run/README.md) | запускатор инструментов: инструмент по имени, каталогу, `.csproj` или `.exe`; свежесть по `mtime`, замыканию `ProjectReference`, `Content` с `CopyToOutputDirectory` и `<ToolDependency>`, сборка при отставании; через него — все C#-инструменты. |
| [worktree](worktree/README.md) | рабочие деревья задач: глобальный .NET tool `IssueWorktree` из NuGet, `run.cmd` — обёртка с `WORKTREE_REPO`; команды `status`, `start`, `sync`, `merge`/`accept`, `close`, `path`, `prune`, `clean-temp`; шаги — `Skills/worktree/SKILL.md`. |
| [serena-proxy](serena-proxy/README.md) | обёртка над глобальным пакетом `SerenaMcpProxy`: пул инстансов по `root`, `GET /health`, `serena_health`, команды `status`/`ensure`/`stop`/`prune`; установка — `dotnet tool install -g SerenaMcpProxy`. |
| [harness-update](harness-update/README.md) | обновление копии харнесса в проекте из снимка: `plan` — показать, `apply` — применить; исключения — `.solodotnetharness/project.json`, миграция старых путей, без автокоммита. |
| [fetch-source](fetch-source/README.md) | загрузка первоисточников с корректной кодировкой: `run.cmd <url>…` — gzip/deflate, определение кодировки по `meta` и профилям языков (`UTF.Unknown`), `.out` + короткий хеш URL, `--charset`, `--profile`, `--raw`, `--html`; пометка `[!] encoding guessed` — кодировка подобрана, а не подтверждена; обёртка над `textkit fetch`, `.out` — `Tools/fetch-source/.out`. |
| [console-utf8](console-utf8/README.md) | запуск команд с кириллицей: stdout/stderr в UTF-8-файлы, `@<файл>` — командная строка из файла, `decode` — перекодировать файл, `suspect <файл>` — найти строки с признаками порчи кодировки (CJK, рамки CP866, `U+FFFD`), код 1 при находках; обёртка над `textkit run\|decode\|suspect`, `.out` — `Tools/console-utf8/.out`. |

Если для схемы нужна анимация или живой холст, посмотрите «Когда PlantUML не хватает» в
[uml/README.md](uml/README.md): там про D2 и Excalidraw. Это внутренние эксперименты, в поставку
харнесса они не входят.

Навыки агента — `Skills/` (`issues`, `worktree`, `code-navigation`, `build`, `harness-update`,
`subagent-review-loop`, `analysis-diagnostics`, `analysis-presentation`, `ux-best-practices`,
`deslop-ui`, `bb`), у каждого указатель
в `.comate/skills/`; инварианты — `AGENTS.md`.
