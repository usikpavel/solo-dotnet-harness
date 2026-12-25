# text

Текстовые утилиты харнесса одним входом: `textkit` — глобальный .NET tool `TextKit` из NuGet;
`run.cmd` в этом каталоге — тонкая обёртка. Объединяет прежние `text-eol`, `ps-utf8-bom`,
`console-utf8`, `md` и `fetch-source`; исходников в харнессе нет.

## Установка и обновление

```cmd
dotnet tool install -g TextKit --version 0.1.0
dotnet tool update -g TextKit
```

Проверка: `textkit --version`. Исходники, команды и опции —
[usikpavel/textkit](https://github.com/usikpavel/textkit); сценарии выбора команд — skill
`skills/textkit/SKILL.md` в том репозитории.

## Запуск

`Tools/text/run.cmd` передаёт вызов глобальному `textkit` и добавляет соглашения харнесса:

- `md` — корень дерева, из которого запущена обёртка, и исключение архивных каталогов
  (`Issues/Done`, `Issues/Backlog`, `Issues/Declined`, `Issues/Delayed`, `RnD/`, `Temp/`);
- `fetch` — каталог `Tools/fetch-source/.out`, если не заданы `-o`/`--out`/`--out-dir`;
- `decode`, `suspect`, `run` — каталог `Tools/console-utf8/.out`, если не задан `--out-dir`.

Явные параметры (`--root`, `--out-dir`, `-o`) обёртка не перекрывает.

```cmd
Tools\text\run.cmd eol "Docs\Разработка\Тестирование.md" --check
Tools\text\run.cmd bom file.ps1
Tools\text\run.cmd decode broken.txt
Tools\text\run.cmd suspect broken.txt
Tools\text\run.cmd run git log --oneline -5
Tools\text\run.cmd md links check
Tools\text\run.cmd fetch <url>
```

| Команда | Что делает | Прежний вход |
|---|---|---|
| `eol` | переводы строк (`--check` — без правки) | `Tools\text-eol\run.cmd` |
| `bom` | перезапись в UTF-8 с BOM | `Tools\ps-utf8-bom\run.cmd` |
| `decode` | перекодировать файл | `Tools\console-utf8\run.cmd decode` |
| `suspect` | найти строки с порчей кодировки | `Tools\console-utf8\run.cmd suspect` |
| `run` | запустить команду с выводом в UTF-8-файлы | `Tools\console-utf8\run.cmd <команда>` |
| `md links check\|fix` | битые относительные ссылки в markdown и `%20` | `Tools\md\run.cmd links check` |
| `fetch` | загрузка URL с корректной кодировкой | `Tools\fetch-source\run.cmd` |

Обёртки `Tools\md`, `Tools\text-eol`, `Tools\ps-utf8-bom`, `Tools\console-utf8` и `Tools\fetch-source` —
тонкие: вызывают `Tools\text\run.cmd` с нужной подкомандой.

## Параметры и значения по умолчанию

Сообщения и `--help` — на английском. Пути и настройки задаются явно; переменные окружения харнесса
(`FETCH_SOURCE_HOME`, `CONSOLE_UTF8_HOME`) и поиск `AGENTS.md` не используются.

- `md links`: `--root` — явный корень; по умолчанию корень git от текущего каталога, иначе текущий
  каталог (в обёртке — корень дерева обёртки). `--exclude <dir>` (повторяемый) — каталоги относительно
  корня, которые не проверяются; `--changed <ветка>` — только изменённые файлы.
- `fetch`: без `--out` и `--out-dir` файл пишется в текущий каталог (в обёртке — в `.out`); `--out <файл>` —
  для одного URL; `--out-dir <каталог>` — для одного или нескольких URL.
- `decode` и `suspect`: `--out-dir` — куда писать `stdout.txt`/`suspect.txt` (по умолчанию текущий
  каталог); `suspect --profile <файл>` — профиль (по умолчанию `.console-utf8.json` в текущем каталоге).
- `run`: только Windows (использует `cmd.exe`).
