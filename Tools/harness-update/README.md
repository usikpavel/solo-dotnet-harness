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
`project.json` хранит только исключения. Настройки проекта (`solution`, `ports`) — в `.solodotnetharness/harness.json`. Подробности — [Конфигурация харнесса.md](Конфигурация харнесса.md).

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
автор смотрит `git diff` и коммитит.

Снимок — чистый шаблон харнесса без личных путей и author-only инструментов. Это каталог экспорта
или zip-архив из GitHub Release: архив распаковывается во временный каталог и удаляется после
работы.

Если в проекте ещё нет этого инструмента, первый прогон делается из исходного харнесса:

```cmd
Tools\harness-update\run.cmd apply --source "<снимок>" --project "<каталог проекта>"
```

## Миграции

`apply` удаляет устаревшие пути, которых больше нет в харнессе:

- `Tools/serena-dotnet` — вендоренный бэкенд;
- `Tools/add-copyright` — удалённый инструмент;
- `Tools/worktree/Worktree`, `Tools/worktree/Worktree.Tests` — исходники worktree до глобального
  `IssueWorktree` (каталоги удаляются рекурсивно, вместе с `bin`/`obj`);
- `Tools/worktree/worktree.slnx`, `Tools/worktree/global.json` — файлы старой сборки worktree;
- `.config/dotnet-tools.json` — локальный манифест старого прокси.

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

Проверки: набор компонентов, исключения, добавление/обновление/удаление, миграции, идемпотентность.
