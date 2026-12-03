# uml

Схемы PlantUML: установка закреплённой сборки, рендер `.puml` в `.svg`/`.png` и проверка синтаксиса.

## Зачем

Mermaid — язык схем по умолчанию: он рендерится прямо в markdown (превью Comate, GitHub) и не оставляет
артефактов. Для заметок и подзадач этого достаточно. [факт]

Для архитектуры и развёртывания Mermaid слаб: C4, component/deployment, пакеты и слои, диаграммы классов
из кода, timing, WBS, Archimate у него отсутствуют или помечены beta. PlantUML закрывает эти разделы,
а native-сборка работает без JVM. [факт]

Граница: **Mermaid — `Issues/` и заметки; PlantUML — `Docs/Архитектура/*.puml` и разовые схемы
развёртывания.** Исходник `.puml` и результат `.svg` коммитятся вместе: превью PlantUML не рисует,
а схема должна открываться без установки инструмента. [решение автора, 13.11.2026]

## Запуск

```cmd
run.cmd ensure                                  :: скачать сборку из plantuml.version и сверить SHA-256
run.cmd render "Docs\Архитектура\Архитектура.puml"   :: → Архитектура.svg рядом с исходником
run.cmd render "Docs\Архитектура" --output-dir "%TEMP%\uml"   :: все схемы каталога в другой каталог
run.cmd render scheme.puml --format png          :: PNG вместо SVG
run.cmd check "Docs\Архитектура"                 :: синтаксис без отрисовки
```

`run.cmd` сам собирает бинарник при первом запуске (`Tools/tool-run`); `render` и `check` при
необходимости сами вызывают `ensure` — отдельный запуск нужен, только чтобы прогреть кэш заранее.

## Команды

| Команда | Что делает |
|---|---|
| `ensure` | Скачивает архив из `plantuml.version`, сверяет SHA-256, распаковывает в кэш; повторный вызов — `fresh`, без сети |
| `render <путь…>` | `.puml` → `.svg` (по умолчанию) или `.png`; каталоги обходятся рекурсивно, служебные (`bin`, `obj`, `.git`, `.out`) пропускаются |
| `check <путь…>` | `-checkonly`: код `0` — синтаксис в порядке, `1` — есть ошибки |

Опции `render`: `--output-dir <каталог>` (по умолчанию результат рядом с исходником), `--format svg|png`.
Общие опции: `--log <файл>`, `--log-level <Trace|Debug|Information|Warning|Error>`.

Коды возврата инструмента: `0` — успех, `1` — ошибка PlantUML, путь не найден или схемы нет.
PlantUML различает `100` (в файле нет схемы) и `200` (ошибки синтаксиса) — оба для `check` провал.

## Версия и кэш

- Версия, адрес архива и SHA-256 — в `plantuml.version`; меняются вместе, вручную. [факт]
- Сборка — GraalVM native image под Windows (`native-plantuml-windows-amd64-*.zip`), без JVM. [факт]
- Кэш — `%LOCALAPPDATA%\solo-dotnet-harness\uml\<версия>\`; он общий на все рабочие деревья (распакованная сборка
  занимает ~130 МБ, дублировать её в каждом дереве незачем).
- Лицензия сборки — GPL: запускаем локально и не распространяем; встроенный Graphviz ставить отдельно
  не нужно. [факт]
- Публичный сервер `plantuml.com` не используем — код наружу не уходит.

## Шрифт и кириллица

`plantuml.config` задаёт `skinparam defaultFontName "Segoe UI"` и подключается через `-config`; файлы
читаются как UTF-8 (`-charset UTF-8`). Без этого PNG может выйти с квадратами вместо кириллицы.
В SVG текст остаётся текстом и наследует шрифт.

## Пример схемы

```plantuml
@startuml
package "Input" {
  [BrokerReportReader] as reader
}
package "TaxAccounting" {
  [BrokerAccountAccounter] as accounter
}
reader --> accounter : BrokerAccountReport
@enduml
```

C4 подключается из встроенной библиотеки — интернет не нужен:

```plantuml
@startuml
!include <C4/C4_Container>
Person(user, "Пользователь")
System(web, "Web.Blazor", "Мастер декларации")
Rel(user, web, "Загружает отчёты")
@enduml
```

## Структура

```
uml.csproj                              проект (net10.0)
Program.cs                              команды ensure/render/check, логирование
Common/ToolPaths.cs                     каталог инструмента в своём дереве
Features/Distribution/                  plantuml.version, скачивание, SHA-256, кэш
Features/Diagrams/                      сбор схем по путям, запуск PlantUML, render, check
plantuml.version                        пин версии, URL и хеша
plantuml.config                         общий конфиг (шрифт)
run.cmd                                 запуск через Tools/tool-run
```

## Ограничения

- Только Windows: берём native-сборку под `windows-amd64`.
- `.puml` и `.svg` живут парой; SVG — сгенерированный артефакт, но коммитится: иначе схему не увидеть
  в предпросмотре и на GitHub.
- Диаграммы классов из C# (`PlantUmlClassDiagramGenerator`) в инструмент не входят: это отдельная
  задача, если понадобится разбор подсистемы.
