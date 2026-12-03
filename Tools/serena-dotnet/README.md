# serena-dotnet — вендоренный `Serena.DotNet` с нашим инструментом диагностики

Задача `179`. В `upstream/` лежат **исходники** [`d-german/serena-dotnet`](https://github.com/d-german/serena-dotnet)
(.NET-реализация Serena, `dotnet tool`); наши правки — в `patches/`. Инструмент нужен нашему контуру
постоянно, поэтому исходники лежат в репозитории, а не подтягиваются скриптом.

## Структура

| Путь | Что это |
|---|---|
| `upstream/` | исходники upstream — **в git** (игнорируются только `bin/`, `obj/`, `.out/`) |
| `UPSTREAM.md` | источник, пин-коммит, таблица наших правок и порядок обновления |
| `run.cmd` | `build` / `test` / `version` / `serve` / `selftest` / `update-upstream -Ref <ref>` |
| `UpdateUpstream/` | ручная утилита обновления `upstream/` (C#): дельта наших правок, `git apply` на новый ref, зеркало результата; сама не запускается |
| `UpdateUpstream.Tests/` | TUnit-тесты утилиты на временных git-репозиториях |
| `SerenaDotnet.Tests/` | TUnit-тесты клона: явный `CloneSelftestTests` на фикстуре `TestSamples/DiagnosticsForFileSample` |
| `TestSamples/` | образцы проектов для тестов: `DiagnosticsForFileSample` — для `get_diagnostics_for_file` |

Пин: `438c730a629aadb1719fa718ad8761452c876e89` — версия **0.4.0** (06.10.2026), она же в NuGet.
Патчи написаны под неё; при обновлении пина они перебазируются и проверяются заново.

## Команды

```cmd
Tools\serena-dotnet\run.cmd build
Tools\serena-dotnet\run.cmd test
Tools\serena-dotnet\run.cmd version
Tools\serena-dotnet\run.cmd serve --project "<каталог>"
Tools\serena-dotnet\run.cmd selftest
Tools\serena-dotnet\run.cmd update-upstream -Ref <ref>   rem обновление upstream (патч собирается на лету)
```

`PLATFORM` в обёртке очищается: Comate выставляет `PLATFORM=saas`, и без этого сборка решения
падает с `MSB4126` (нет конфигурации `Release|saas`).

`version` и `serve` **сами собирают** `serena.exe`, если бинарника нет (`:ensure`); `selftest` запускает
`SerenaDotnet.Tests\run.cmd`, который собирает клон и гоняет явный тест. `build` перед ними не нужен —
он остаётся для принудительной пересборки и для `test`.

## Как клон живёт в нашем контуре

| Что | Как |
|---|---|
| Запуск инстанса | `Tools\serena-proxy\run.cmd ensure "<корень>"` — прокси поднимает `serve --transport streamable-http --port N --project <корень>` (бэкенд `--backend serena-dotnet`, иначе `SERENA_BACKEND`) |
| Подключение | `Tools\serena-proxy` (`.comate/mcp.json`: `streamableHttp` на `http://localhost:9181/mcp`) — клиент не менялся, клон отдаёт тот же протокол (`POST /mcp`, `Mcp-Session-Id`) |
| Scope решения | прокси задаёт переменную `SERENA_CSHARP_SOLUTIONS` по пути из `harness.json` (по умолчанию `Source Code/Source Code.slnx`); иначе клон отказывается открывать workspace, когда в дереве больше одного решения |
| Гашение | `Tools\serena-proxy\run.cmd stop "<корень>"` (дерево процессов, включая Roslyn LS) |

## Обновление upstream — вручную

`upstream/` — вендоренный код; пин и наши правки описаны в `UPSTREAM.md`. Обновление не автоматическое:
его запускают вручную, когда нужно перейти на новый ref. Утилита — `UpdateUpstream`, тесты —
`UpdateUpstream.Tests`.

```cmd
Tools\serena-dotnet\run.cmd update-upstream -Ref <ref>
Tools\serena-dotnet\run.cmd update-upstream -Ref <ref> -DryRun
```

Утилита клонирует upstream на пин из `UPSTREAM.md`, накладывает наш `upstream/`, снимает дельту,
применяет её на новом ref; при конфликте `upstream/` не меняется, дельта сохраняется в
`.out/update-conflict.patch`. В сборку, тесты и `Tools\check` не входит; без явного запуска ничего
не делает.

## Что мы добавили в upstream

- `get_diagnostics_for_file` — в upstream 0.4.0 его нет: хранение `textDocument/publishDiagnostics`
  и `RequestDiagnosticsAsync` в `LspClient`, инструмент `GetDiagnosticsForFileTool`, регистрация в
  `BuildToolRegistry`, тесты. Отказ языка отдаётся как `status=unknown`, а не как «ошибок нет».
- HTTP-транспорт: `serve --transport streamable-http --port <порт>` (эндпоинт `/mcp`).
- Из `Serena.Mcp.csproj` убраны явные ссылки `Microsoft.Extensions.Hosting`/`Logging` (`NU1510`
  как ошибка после добавления `FrameworkReference Microsoft.AspNetCore.App`).
- `Serena.Lsp.csproj` явно тянет `MessagePack` 2.5.307 (актуальная 2.5.x): `StreamJsonRpc` 2.26.150
  требует `>= 2.5.307`, а в 2.5.302 была уязвимость GHSA-qhrr-8q5h-9q3h (вложенные массивы
  переполняют лимит буфера). Без явной ссылки на актуальную версию сборка из чистого дерева падает
  `NU1605` (warnings-as-errors).

## Оговорки

| Оговорка | Что значит |
|---|---|
| Roslyn LS ставится отдельно | Клон ищет `roslyn-language-server` в `~/.dotnet/tools` и PATH и при отсутствии ставит его сам (`dotnet tool install -g roslyn-language-server --prerelease`). У `oraios/serena` своя копия в `~/.serena/language_servers/` — это две разные установки |
| Символьные инструменты по `upstream/` не работают | Файлы клона не входят в модель проектов корня: `get_symbols_overview` вернёт только namespace. Правки по клону — текстовыми инструментами (`search_for_pattern`, `replace_content`) |
| Первая загрузка решения | Холодный Roslyn грузит 43 проекта минутами; диагностика до готовности вернёт `unknown` — это ожидаемо, а не «чисто» |
| Вендор и наш `.editorconfig` | Ключи нашего корневого `.editorconfig`, которых нет у клона, наследуются в его сборку; проверено сборкой — собирается |
