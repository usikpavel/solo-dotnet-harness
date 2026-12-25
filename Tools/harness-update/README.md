# harness-update

Обновление копии харнесса в проекте из снимка: инструмент идемпотентно ставит и обновляет компоненты,
удаляет устаревшие файлы и не трогает проектное.

## Что обновляется

- `Tools/*` — инструменты харнесса, включая `Tools.Common`.
- `Skills/*` и указатели `.comate/skills/*`.
- `.comate/rules/*.mdr`.

По умолчанию ставятся **все** компоненты снимка. Проектные инструменты, которых нет в снимке, не
трогаются. `AGENTS.md`, `README.md`, `MEMORY.md`, `Docs/README.md`, `Tools/README.md`, `onboarding.md`,
`.vscode/`, `.comate/mcp.json`, `.solodotnetharness/harness.json` в набор не входят и не перезаписываются.

`.solodotnetharness/` — состояние раскатки, а не общий конфиг: `installed.json` пишет сам апдейтер,
`project.json` хранит только исключения. Настройки проекта (`solution`, `ports`, `baseBranch`) — в `.solodotnetharness/harness.json`. Подробности — [Конфигурация харнесса.md](Конфигурация харнесса.md).

### Звук завершения ответа

`harness-update` читает поле `sound` из `.solodotnetharness/harness.json`:

- `hook` — добавляет или сливает `Stop`-хук `play-done` из `Tools/play-done/hooks.example.json` в
  `.comate/hooks.json` (другие хуки сохраняются) и заменяет старую строку «`play-done` последним
  действием» в `AGENTS.md` на строку про `sound`;
- `agent` или `off` — убирает наш `Stop`-хук `play-done` из `.comate/hooks.json`, если он есть;
- поля нет — печатает `agent-followup`: агенту нужно спросить пользователя и выбрать режим
  (`onboarding.md`, «Звук завершения ответа»).

Если `.comate/hooks.json` не разбирается как JSON или в `AGENTS.md` нет знакомой строки, файл не
портится: `harness-update` печатает задание агенту поправить вручную.

## Исключения

Файл `.solodotnetharness/project.json` в проекте — необязательный:

```json
{
  "excludeTools": ["check", "md"],
  "excludeSkills": ["build"],
  "excludeRules": ["serena-root.mdr"]
}
```

Если пользователь удалил инструмент и не хочет возврата, он добавляет его в `excludeTools`.
Исключённый компонент не устанавливается и не обновляется; уже лежащие файлы не трогаются.

## Запуск

```cmd
Tools\harness-update\run.cmd plan --source "<каталог или zip>"
Tools\harness-update\run.cmd apply --source "<каталог или zip>"
```

`--project <каталог>` — корень проекта, по умолчанию текущий каталог. `plan` ничего не пишет;
`apply` требует чистое дерево git (кроме `.solodotnetharness/`) и сам не коммитит. После `apply`
автор смотрит `git diff` и коммитит. Скопированные файлы получают текущее время изменения: `tool-run`
в проекте видит обновлённый инструмент как устаревший и собирает новый бинарник.

Снимок — чистый шаблон харнесса без личных путей и author-only инструментов. Это каталог экспорта
или zip-архив из GitHub Release: архив распаковывается во временный каталог и удаляется после
работы.

Если в проекте ещё нет этого инструмента, первый прогон делается из исходного харнесса:

```cmd
Tools\harness-update\run.cmd apply --source "<снимок>" --project "<каталог проекта>"
```

## Занятые файлы

Перед изменениями `apply` проверяет файлы плана. Если файл занят другим процессом или недоступен для
записи, `apply` печатает список таких файлов, выходит с кодом 1 и ничего не меняет в проекте. Закройте
процесс и повторите.

Файлы `bin/`, `obj/`, `.out/`, `TestResults/` в снимок не входят, а запущенный `run.cmd` файл не
держит. Поэтому открытые окно VS Code, задача Serena и просмотр задач обновлению не мешают. Занятыми
бывают файлы, открытые на запись другим приложением, и исполняемые файлы в устаревших каталогах
миграции.

## Миграции

`apply` удаляет устаревшие пути, которых больше нет в харнессе:

- `Tools/serena-dotnet` — вендоренный бэкенд;
- `Tools/add-copyright` — удалённый инструмент;
- `Tools/worktree/Worktree`, `Tools/worktree/Worktree.Tests` — исходники worktree до глобального
  `IssueWorktree` (каталоги удаляются рекурсивно, вместе с `bin`/`obj`);
- `Tools/worktree/worktree.slnx`, `Tools/worktree/global.json` — файлы старой сборки worktree;
- `.config/dotnet-tools.json` — локальный манифест старого прокси;
- `Tools/md/Md`, `Tools/md/Md.Tests`, `Tools/md/md.slnx`, `Tools/md/global.json` — исходники `md` до
  глобального `TextKit`; так же исходники и файлы старой сборки у `text-eol` (`TextEol`), `ps-utf8-bom`
  (`PsUtf8Bom`), `console-utf8` (`ConsoleUtf8`), `fetch-source` (`FetchSource`). Каталоги удаляются
  рекурсивно, `run.cmd` и `README.md` остаются.

Старые исходники `Tools/serena-proxy` удаляются обычным обновлением: в снимке остаются только
`run.cmd` и `README.md`.

## Корень деревьев после обновления

`issue-worktree` по умолчанию использует `.<репозиторий> worktrees`. Если в проекте деревья лежат
в старом `<репозиторий> worktrees`, после `apply` они станут `foreign`: новые деревья уйдут в новый
корень, старые не найдутся. Обновитель деревья не переносит.

Два пути — оставить старый корень через `WorktreesRoot` в `%LOCALAPPDATA%\issue-worktree\appsettings.Local.json`
(Linux — `$XDG_CONFIG_HOME/issue-worktree/appsettings.Local.json`) или переселить деревья командой
`git worktree move`; подробности — в публичном README `issue-worktree`.

## Состояние

После `apply` пишется `.solodotnetharness/installed.json`: источник (каталог или архив), коммит
источника (у архива GitHub его нет), время, состав компонентов и исключения. Файл коммитится
вместе с обновлением.

## Тесты

```cmd
Tools\harness-update\HarnessUpdate.Tests\run.cmd
```

Проверки: набор компонентов, исключения, добавление/обновление/удаление, миграции, идемпотентность,
занятые файлы, время изменения скопированных файлов.
