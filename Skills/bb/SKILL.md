---
name: bb
description: >-
  bb как единое окно над проектами: поток задачи в существующем worktree, провайдер acp-comate, заголовок #NNN, завершение через issues review и worktree accept. Использовать всегда, когда работа идёт в bb, нужно завести поток по задаче, подключить проект или провайдер, даже если инструмент не назван.
---

# bb

bb — локальный оркестратор агентов: один сервер, несколько проектов, потоки (threads), ACP-провайдеры.
Пилот и принятые решения — []().

## Единица работы не меняется

- Задача (`Issues/NNN`) — источник истины; worktree задачи — среда потока; thread — расходуемая сессия.
- bb project = отдельный репозиторий; потоки группируются по проектам в `thread-list`.
- Сервер слушает только loopback; наружу не выставляем.

## Поток  Создать поток в **существующем worktree задачи**: `--environment "<путь>"` (`project-checkout`,
   `managed: false`), не в managed worktree. При attach bb не создаёт ветку, не запускает
   `.bb-env-setup.sh`, не удаляет дерево.
2. Заголовок — `#NNN — <название>`; первый промпт — номер задачи и ссылка на файл.
3. Serena root — worktree задачи; новый корень под bb не заводим.
4. Завершение: `Tools/issues review <NNN>` → после ревью `Tools/worktree accept <NNN> --done`.
   Поток остановить/архивировать **до** `accept`/`close`.

Managed worktrees bb — только эксперименты; Worktree-плагин в основном профиле отключён.

## Провайдер acp-comate

- `comatecli` — глобально на аккаунт (`npm i -g @comate/comatecli@2.0.0`), `comate-acp@0.1.5` — тоже;
  в bb регистрируются как провайдер `acp-comate`.
- Модель указывать явно: `auto` не принимается (`Model 'auto' not found`); `Max` — `--reasoning-level max`.
- bb инжектит `<dataDir>/AGENTS.md` и `<workspace>/.bb/AGENTS.md`; корневой `AGENTS.md` читает сам
  `comatecli`. Проектные MCP из `.comate/mcp.json` доступны; `.comate/mcp.local.json` — только ACP-серверы.

## Известные дефекты

- `bb thread-list prefs list` на Windows периодически падает с libuv assertion (код `3221226505`) после
  корректного вывода — 44.1. Обход: читать/менять настройки через UI;
  код возврата не считать признаком неверных настроек.
