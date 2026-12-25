# dotnet-build

Сборка и тесты решения «Source Code»: `dotnet build`/`dotnet test` с отфильтрованным выводом, чтобы агент
видел только ошибки и упавшие тесты. Полный вывод всегда пишется в `.out/<режим>.log` (UTF-8).

Главный solution — путь из `.solodotnetharness/harness.json` (по умолчанию `Source Code/Source Code.slnx`); каталог
solution — корень кода для `all`, `test --list` и поиска проектов; `Tools/` исключён.

## Запуск

```
Tools\dotnet-build\run.cmd build [<цель>… | --changed [--base <ветка>]] [-c Debug|Release|Tests] [-Warnings] [-NoRestore] [-NoBuildRefs] [-NoStaleCheck] [-MaxLines N]
Tools\dotnet-build\run.cmd test <цель | --changed | --list> [-Filter <подстрока>] [-Exclude <подстрока>] [-NoBuild] [те же ключи]
Tools\dotnet-build\run.cmd all [-Only <подстрока>] [-Exclude <подстрока> …] [-Warnings] [-NoRebuild] [-c …] [-MaxLines N]
```

Длинные имена (`--configuration`, `--no-buildrefs`, …) и прежние PS-имена (`-Configuration`, `-NoBuildRefs`, …)
эквивалентны — команды из старой документации работают без правки.

**`--changed` — только затронутое.** Изменённые файлы (коммиты ветки, рабочая копия, неотслеживаемые) →
ближайший `.csproj`; для `test --changed` — тестовые проекты, которые прямо или транзитивно ссылаются на
затронутые. `Tools/**` в цели не входят: их бинарники собирает свой `run.cmd` (печатается `note`). Изменение
корневого `global.json`, `Directory.Build.*`, `.editorconfig` или решения переключает на всё решение.
`test --list` показывает тестовые проекты решения. База для `--changed` — `--base`, иначе `baseBranch`
из `.solodotnetharness/harness.json`, иначе `dev`.

`run.cmd` сам собирает бинарник при первом запуске (`dotnet build … -c Release`).

## Подкоманды

| Подкоманда | Что делает |
|---|---|
| `build` | Сборка всего решения (цели не указаны) или указанных проектов/файлов |
| `test` | Прогон тестов одного проекта; печатает только упавшие тесты с тремя кадрами стека |
| `all` | Сборка каждого проекта решения **по отдельности** — обход проектов, которые обычная сборка пропускает |

## Контейнер дерева и число узлов

. Перед запуском `dotnet` инструмент вступает в job object дерева
`Local\myl-build-<16 hex от корня>`: узлы MSBuild, сервер MSBuild и `VBCSCompiler` рождаются внутри
и умирают вместе с деревом. Держит контейнер `serena-proxy` (живёт столько же, сколько окно студии),
а `serena-proxy stop "<корень>"` гасит его содержимое сразу. Контейнера нет (прокси не запущен) —
создаём свой: узлы умирают вместе с инструментом, хвостов не остаётся.

Сколько узлов: `-maxcpucount:3`. Замер 204 (полная пересборка `Source Code.slnx`, 43 проекта, 12 ядер,
`-t:Rebuild`, пул перед прогоном погашен):

| Узлов | По часам, с | Пул после сборки |
|---|---|---|
| 12 | 53.6; 48.3 | 13 процессов / 2.31 ГБ |
| 6 | 41.8 | 7 / 1.60 ГБ |
| 3 | 39.3; 39.8; 40.1; 38.2 | 4 / 1.20 ГБ |
| 2 | 36.4; 38.0 | 3 / 1.05 ГБ |
| 1 | 40.9; 40.5; 44.3 | 2 / 0.90 ГБ |

Больше трёх не ускоряет: решение собирается почти цепочкой, а 12 логических ядер — это 6 физических.
Вес дают не узлы, а сервер MSBuild и `VBCSCompiler` (0.9 ГБ даже при одном узле).

`VBCSCompiler` Roslyn запускает отцепленно, поэтому после сборки инструмент забирает его в контейнер окна
(`Local\myl-proxy`, `TreeJob.Adopt`) — если прокси запущен. Компилятор общий на пользователя, значит и
контейнер у него окно: закрытие дерева его не гасит, а с закрытием окна он умирает.
Прокси не запущен — компилятор не забираем: переиспользование сохраняется, хвост доживёт до таймаута
простоя. Отключать общий компилятор (`-p:UseSharedCompilation=false`) невыгодно: пересборка двух проектов
9.8 с против 14.5–15.3 с.

## Что важно знать

- **`PLATFORM=saas` сбрасывается в самом инструменте.** Comate выставляет эту переменную, MSBuild считает её
  глобальным свойством и падает на конфигурации `Debug|saas`.
- **`-NoBuildRefs` собирает только сам проект**, ссылки берёт из `bin` как есть. Поэтому перед прогоном
  инструмент пересобирает **протухшие** проекты замыкания ссылок (зависимости — первыми), иначе тест
  падает с `MissingMethodException`/`CS0006` и это выглядит как дефект кода. `-NoStaleCheck` отключает
  проверку.
- **`-Filter`** — подстрока `FullyQualifiedName`; несколько — через запятую (соединяются `|`). Слагаемое с
  оператором VSTest (`TestCategory=Unit`) передаётся как есть. `-Exclude` — через запятую, соединяется `&`.
- **`all` собирает с `-t:Rebuild`**: инкрементальная сборка может счесть проект актуальным и не показать
  ошибки анализаторов (`IDE0005` и прочие). `-NoRebuild` — быстрее, но с этой оговоркой.

## Проекты `Tools/` — не здесь

Бинарник инструмента собирает его `run.cmd` через `Tools/tool-run`: тот проверяет свежесть по коду **и** по
статике `wwwroot/**` и всегда собирает Release. Этот инструмент про статику не знает, поэтому на проект под
`Tools/` (кроме `*.Tests`) **отказывает** с кодом `2` и печатает, какой `run.cmd` нужен:

```
[dotnet-build] Tools\example\Example.csproj: Tools/ project - build it with its run.cmd -> Tools\example\run.cmd
[dotnet-build] The tool builder keeps the exe fresh (code and wwwroot). Use -Force to build here anyway.
```

`-Force` / `--force` — осознанный обход для разовой диагностики. Тестовые проекты инструментов (`*.Tests`)
собираются и гоняются здесь; проекты на Microsoft.Testing.Platform (TUnit, `MSTest.Sdk`, пакет
`Microsoft.Testing.Platform*`) определяются по `.csproj`/`Directory.Build.*` и запускаются приложением тестов
напрямую — `dotnet test` для них на .NET 10 падает до запуска. `-Filter` для MTP — подстрока имени теста
(дерево `--treenode-filter`, несколько — альтернативы в последнем сегменте); `-Exclude` и VSTest-выражения
(`TestCategory=…`) для MTP не поддержаны — инструмент отказывает с кодом `1`.

## Вывод

Сборка:

```
=== build Tests.Unit.Other.csproj | Debug | exit 0 | raw 60 line(s) ===
Build succeeded.
    20 Warning(s)
    0 Error(s)
full log: …\Tools\dotnet-build\.out\build.log
```

Тесты:

```
=== test Tests.Unit.Other.csproj | Debug | exit 1 | raw 120 line(s) ===

Failed Tests.Unit.Other.RecordTests.City_Is_Kept
  Expected 1 but was 2
  Stack Trace:
    at …
Failed!  - Failed: 1, Passed: 41, Skipped: 0, Total: 42
full log: …\Tools\dotnet-build\.out\test.log
```

`all` печатает `[i/n] Имя`, затем таблицу `ok/FAIL … issues: K` и блоки ошибок по упавшим проектам;
полный лог — `.out/all.log`.

Коды возврата: `0` — успех, `1` — ошибки сборки/тестов или нет цели.

## Устройство

```
dotnet-build.slnx                      солюшн (saas-платформа)
global.json                            раннер тестов Microsoft.Testing.Platform (см. стандарт)
run.cmd                                запуск с автосборкой, ставит DOTNET_BUILD_HOME
DotnetBuild/Program.cs                 корневая команда, сброс PLATFORM, четыре подкоманды
DotnetBuild/Common/RepoPaths.cs        каталог инструмента → корень, .solodotnetharness/harness.json, «Source Code», .out
DotnetBuild/Common/DotnetRunner.cs     запуск dotnet, полный лог в файл
DotnetBuild/Features/Cli/CliOptions.cs общие опции (длинные имена + прежние PS-имена)
DotnetBuild/Features/Build/            build: разбор целей, сборка, свежесть зависимостей
DotnetBuild/Features/Tests/            test: VSTest и MTP (TUnit), фильтры и прогон
DotnetBuild/Features/All/              all: проекты по одному
DotnetBuild/Features/Diff/             diff: DiffDiagnostics и отчёт
DotnetBuild/Features/Output/           отбор строк вывода и компактная печать
DotnetBuild.Tests/                     TUnit-тесты (17), свой run.cmd — dotnet test
```
