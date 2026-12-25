---
name: issues
description: >-
  Задачи Issues/: найти и прочитать по номеру, завести, взять в работу, перенести в Review, статус очередей. Использовать всегда, когда упоминается задача или подзадача, номер issue, Issues/, Backlog, In Progress, Review, Done, «заведи задачу», «прочитай задачу NNN», даже если инструмент не назван: сначала `Tools\issues\run.cmd show <NNN>`, не `Glob`/Serena/чтение по угаданному пути.
---

# Issues

Инструмент — `Tools\issues\run.cmd` (обёртка над глобальным `issues` из `IssuesMcp`, задаёт `ISSUES_REPO`); команды и опции — `Tools/issues/README.md`; инварианты — `AGENTS.md`,
«Issues Workflow».

База задач — поле `baseBranch` в `.solodotnetharness/harness.json`, иначе `dev`; ключ `--base`
перекрывает настройку.

1. **Прочитать** — `show <NNN[.M]>` (`--path-only` — **абсолютный** путь). **Любой агент, включая
   основной:** номер задачи в запросе — сразу `show`; `Glob`, Serena и `Read` по угаданному пути для
   `Issues/**` не используем. Перед `Edit`/`Write` существующего файла — один `Read` по пути из
   `--path-only` (требование клиента); содержимое читаем `show`. Поиск идёт по всем деревьям, путь
   собирать руками не надо: код `2` — задачи нет; код `3` — номер есть в нескольких копиях, повтори
   с `--tree <дерево>` (имя печатает `find` или `Tools\status\run.cmd <NNN>`) или `--queue`.
2. **Завести** — `counter reserve` (номер и `COUNTER.md` уже в `dev`), затем файл
   `Issues/<очередь>/<NNN>. <Категория> - <название>.md`. `counter set` не нужен.
3. **Взять в работу** — `Tools\worktree\run.cmd start <NNN>`; подзадача — `move <NNN.M> --tree <дерево>
   --to "In Progress"` (чистому файлу хеш не нужен; изменённому — `show <NNN.M> --hash` или `--force`).
4. **Сдать в Review** — `Tools\check\run.cmd` зелёный, в файл первым разделом после заголовка —
   «Краткое резюме»: перечень, что выполнено по задаче; затем `review <NNN> --tree <дерево> --note "что
   сделано"`: маркер в «Состоянии работ», перенос в `Review`, коммиты и проверка strict — одной
   командой. Подзадача едет
   сразу, родитель остаётся `In Progress`; проверка — `issues status --strict`.
5. **Мерж** — после ревью автора: `worktree accept <NNN> --done` (файл задачи уезжает в `Issues/Done`).
6. **Где задача и что дальше** — `Tools\status\run.cmd <NNN>`: очередь, путь, дерево, ветка,
   ahead/behind, merged, ready и следующее действие (`next`) одной сводкой. Паспорт задачи без чужих
   очередей — `issues resume <NNN>`: вхождения, подзадачи, коммиты задачи, правки `Issues/`, `файл:`;
   `--full` — все коммиты и `diff --stat`, текста задачи в паспорте нет.

Коды: `0` — успех, `1` — вход, `2` — не найдено, `3` — несколько очередей. `branch=no`/`merged=no` у
`status` — отсутствие ветки, а не невлитость; точно — `git merge-base --is-ancestor <sha> dev`.

## Очереди и файлы

- Задачи — markdown `Issues/<очередь>/{ddd}. {категория} - {название}.md`; категории: `Bug`, `Feat`,
  `Refactor`, `Arch`, `Infra`, `Docs`, `Test`, `Research`, `Report`; неизвестная — `Other`.
- Очереди: `Immediately` (срочное), `Backlog` (плановое), `In Progress`, `Review`, `Delayed`,
  `Declined`, `Done` (ведёт автор).
- Подзадачи `NNN.M` живут в подкаталоге задачи (`Issues/In Progress/NNN/NNN.M. …md`), номер из
  счётчика не берут; выполненная подзадача едет в `Review` сразу, родитель остаётся `In Progress`.
- `[готово к ревью]` — строка в «Состоянии работ»; файл с маркером не живёт в `In Progress`.
- Опустевшие каталоги задач (`Issues/<очередь>/NNN/`) после переноса последнего файла удаляются сами
  (`move`, `review`, `worktree start`, `accept --done`); накопленные остатки убирает
  `issues cleanup [--tree <дерево>] [--dry-run]`.
- Номер — только `counter reserve`; `COUNTER.md` руками не читаем и не правим.

Не делать: искать задачи `Glob`/`dir`/`Get-ChildItem` и Serena; читать `COUNTER.md`; переносить
`Move-Item`; мержить в `dev` до ревью.
