# Вендоренный upstream: источник, пин, обновление

Задача `179`. В `upstream/` лежат **исходники** `d-german/serena-dotnet` (MIT) — в нашем репозитории,
в git не игнорируются (игнорируются только `bin/`, `obj/`, `.out/`). Отдельных патчей нет: наши правки
живут обычными коммитами в этом дереве. [решение автора 14.10.2026]

| Параметр | Значение |
|---|---|
| Источник | `https://github.com/d-german/serena-dotnet.git` |
| Пин | commit: `438c730a629aadb1719fa718ad8761452c876e89` — версия 0.4.0, 06.10.2026 |
| Сборка | `Tools\serena-dotnet\run.cmd build` |
| Обновление | не автоматизировано (порядок ниже) |

## Что мы изменили относительно upstream 0.4.0

Перечень — чтобы при обновлении понимать, что переносить руками. Наши **новые** файлы перечислены ниже;
у файлов самого upstream шапки нет.

| Файл | Что |
|---|---|
| `src/Serena.Core/Tools/DiagnosticsTools.cs` | **новый**: инструмент `get_diagnostics_for_file`; при молчании языка отдаёт `status: unknown`, а не «ошибок нет» |
| `src/Serena.Core/Tools/ReplaceInFilesTool.cs` | **новый**: инструмент `replace_in_files` — правка одного блока в N файлах с гардом `expected_count`, `dry_run` и фильтрами глобов (задача `180.2`) |
| `src/Serena.Core/Hooks/ToolHooks.cs` | `replace_in_files` в списке файловых правок (напоминание предпочитать символьные инструменты) |
| `tests/Serena.Core.Tests/ReplaceInFilesToolTests.cs` | **новый**: тесты инструмента (гард, `dry_run`, глобы, regex) |
| `tests/Serena.Core.Tests/Phase2Tests.cs`, `Phase3Tests.cs` | ожидаемое число инструментов реестра приведено к нашему набору (`38` → `40`): наши добавки (`get_diagnostics_for_file`, `replace_in_files`) в upstream-тесты не попадали |
| `src/Serena.Lsp/LanguageServerWarmingException.cs` | `uptime` в тексте исключения форматируется инвариантно (`0.0`, `InvariantCulture`): на русской локали выходило `uptime 837,9s` |
| `src/Serena.Lsp/Client/LspClient.cs` | хранение `publishDiagnostics`, `RequestDiagnosticsAsync`: сначала pull `textDocument/diagnostic`, затем откат на push; `NotifyWatchedFilesChangedAsync` — рассылка `workspace/didChangeWatchedFiles` из `FileChangeNotifier` |
| `src/Serena.Lsp/Client/LspRequestClient.cs` | обёртка `DocumentDiagnosticAsync` |
| `src/Serena.Lsp.Protocol/Types/RequestParams.cs` | `DocumentDiagnosticParams`, `DocumentDiagnosticReport` |
| `src/Serena.Lsp.Protocol/ClientCapabilitiesFactory.cs` | клиентская capability `textDocument.diagnostic` |
| `src/Serena.Mcp/Program.cs` | регистрация инструментов (`get_diagnostics_for_file`, `replace_in_files`); HTTP-транспорт (`serve --transport streamable-http`), `--port`, `--backend`; в HTTP-режиме нет parent-watcher |
| `src/Serena.Mcp/Serena.Mcp.csproj` | `ModelContextProtocol.AspNetCore` + `FrameworkReference Microsoft.AspNetCore.App`; убраны лишние ссылки Hosting/Logging (`NU1510` как ошибка) |
| `src/Serena.Lsp/Serena.Lsp.csproj` | явная ссылка `MessagePack` 2.5.307 (актуальная 2.5.x): `StreamJsonRpc` 2.26.150 требует `>= 2.5.307`, иначе даунгрейд и `NU1605` в сборке из чистого дерева |
| `src/Serena.Cli/Program.cs` | команда `serve` с `--transport` и `--port` |
| `tests/Serena.Core.Tests/DiagnosticsToolTests.cs`, `tests/Serena.Mcp.Tests/DiagnosticsRegistrationTests.cs` | **новые**: тесты инструмента и его регистрации |
| `src/Serena.Core/Project/FileChangeNotifier.cs` | **новый**: синхронизация файловой системы с языком (аналог `ls_sync_file_system_changes` в oraios): снимок mtime отслеживаемых файлов, диф Created/Changed/Deleted, `workspace/didChangeWatchedFiles`; первый вызов — только база |
| `src/Serena.Core/Agent/SerenaAgent.cs` | `SyncFileSystemChangesAsync` — рассылка изменений файловой системы запущенным языкам; базовая линия снимается при старте языка |
| `tests/Serena.Core.Tests/FileChangeNotifierTests.cs` | **новый**: диф mtime и правило «первый вызов — только база» |
| `src/Serena.Lsp/LanguageServerConfig.cs` | `Language.CSharp` обслуживает и `*.razor` (паттерны `["*.cs", "*.razor"]`, отделено от `CSharpOmniSharp`): `.razor` открывается в C#-сервере (задача `180.9`) |
| `src/Serena.Core/Editor/SymbolRetriever.cs` | `.razor` добавлен в `s_sourceExtensions` (задача `180.9`); outline файла — через `RazorComponentSymbols.RequestAsync`, ссылки по классу компонента — через якорь-тег (`FindRazorComponentReferencesAsync`) (задача `180.11`) |
| `src/Serena.Lsp/Client/RazorComponentSymbols.cs` | **новый**: для `.razor` добавляет **класс компонента** (из `workspace/symbol`) в outline файла — иначе `find_symbol`/`get_symbols_overview` его не видят (задача `180.11`) |
| `src/Serena.Lsp/LanguageServers/MvpLanguageServers.cs` | после `solution/open` дополнительно `project/open` по проектам области: без этого Roslyn не отдаёт классы Razor-компонентов через `workspace/symbol` (задача `180.11`) |
| `tests/Serena.Lsp.Tests/LanguageExtensionsTests.cs` | случай `.razor` → `Language.CSharp` (задача `180.9`) |
| `src/Serena.Core/Tools/CodeEditorTools.cs`, `src/Serena.Core/Tools/FileTools.cs` | `Required` в схемах приведён к коду: `mode` (`replace_content`), `recursive` (`list_dir`), `relative_path` (`find_file`) — `Required: false` + `DefaultValue` (задача `180.14`) |
| `src/Serena.Lsp/Client/LspClient.cs`, `src/Serena.Lsp/LanguageServers/MvpLanguageServers.cs` | `Partial` — только по **реальной ошибке загрузки проекта** (LSP `MessageType.Error`, `GetProjectLoadFailures`), а не по советам NuGet и не по «тишине» Roslyn: критерий стал отражать реальную полноту workspace (задача `180.15`) |
| `src/Serena.Core/Tools/CodeEditorTools.cs`, `src/Serena.Core/Tools/WorkflowTools.cs`, `src/Serena.Core/Tools/MemoryConfigShellTools.cs`, `src/Serena.Lsp/IServerReadyStateSink.cs`, `README.md` | `rename_symbol` и `safe_delete_symbol` больше не блокируются на `Partial`: операция выполняется, а ответ помечается `completeness: not_guaranteed` (`PartialWorkspaceResult`); тексты готовности и справки приведены к этому (задача `180.15`) |

## Как обновить upstream

Патч в репозитории не хранится: он собирается **в момент обновления** — из нашего дерева и пина.

```cmd
Tools\serena-dotnet\run.cmd update-upstream -Ref <коммит|тег|ветка>   rem обновить
Tools\serena-dotnet\run.cmd update-upstream -DryRun                    rem только показать дельту
```

Что делает `UpdateUpstream` — ручная C#-утилита (`Tools/serena-dotnet/UpdateUpstream`, тесты `UpdateUpstream.Tests`):

1. клонирует upstream на пин из таблицы выше (база) и накладывает на неё наше дерево;
2. снимает дельту (`git diff --cached`) — это и есть «наш патч»;
3. клонирует upstream на новый ref и накладывает дельту: если upstream правил те же строки,
   `git apply` падает и **ничего не меняет** — конфликт разбирается вручную;
4. синхронизирует результат в `upstream/` и печатает, что делать дальше (сборка, тесты, `selftest`).

После успешного обновления — обновить пин в таблице выше.

Обновление не автоматическое: запускаем его вручную, когда нужно; сама утилита в сборку, тесты и
`Tools\check` не входит. [решение автора 14.10.2026]
