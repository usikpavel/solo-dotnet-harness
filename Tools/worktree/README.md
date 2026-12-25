# worktree

Рабочие деревья задач: `git worktree` и задачи `Issues/`. Инструмент — глобальный .NET tool
`IssueWorktree` из NuGet (команда `issue-worktree`); `run.cmd` в этом каталоге — тонкая обёртка.
Исходники и полная документация — [usikpavel/issue-worktree](https://github.com/usikpavel/issue-worktree).

## Установка и обновление

```cmd
dotnet tool install -g IssueWorktree --version 0.1.0
dotnet tool update -g IssueWorktree
```

Проверка: `issue-worktree --version`. Версии и изменения — в
[CHANGELOG](https://github.com/usikpavel/issue-worktree/blob/main/CHANGELOG.md).

Долгоживущих процессов у инструмента нет: каждая команда завершается сама. Перед
`dotnet tool update -g IssueWorktree` достаточно дождаться конца текущей команды (например, `start` или
`sync` со сборкой дерева); специально останавливать ничего не нужно.

## Обёртка

`run.cmd` ставит `WORKTREE_REPO` в корень этого репозитория и вызывает `issue-worktree %*`.
Глобальный инструмент запускается из `%USERPROFILE%\.dotnet\tools`, где корня репозитория нет;
переменная задаёт корень дерева задачи. Без установленного инструмента обёртка печатает команду
установки и выходит с кодом 1.

Команды: `status`, `path <NNN>`, `prune`, `start <NNN>`, `sync [<NNN>]`, `merge <NNN>`, `accept <NNN>`,
`close <NNN>`, `clean-temp <NNN>`; коды возврата — 0–6. Опции и примеры — в публичном README.

## Настройки

Корень деревьев по умолчанию — `.<репозиторий> worktrees` рядом с репозиторием; `--worktrees-root`
сильнее файлов настроек. Шаблон `appsettings.json` лежит в пакете, локальные настройки — вне пакета:
`%LOCALAPPDATA%\issue-worktree\appsettings.Local.json` на Windows,
`$XDG_CONFIG_HOME/issue-worktree/appsettings.Local.json` (или `~/.config/issue-worktree/…`) на Linux.

База задач — `--base`, иначе `baseBranch` из `.solodotnetharness/harness.json`, иначе `BaseBranch` из
`appsettings` (по умолчанию `dev`).

Язык и нужна ли сборка дерева инструмент определяет по маркерам; каталог можно описать явно в
`worktree.projects` в `.solodotnetharness/harness.json` (поля `path`, `language`, `build`).
Подробности — в публичном README. Шаги — `Skills/worktree/SKILL.md`, инварианты — `AGENTS.md`.

## Для разработки инструмента

Исходников здесь нет: код, тесты и релизы — в публичном репозитории `issue-worktree`. Правка
инструмента — задача в том репозитории, затем новая версия в NuGet и `dotnet tool update -g IssueWorktree`.
