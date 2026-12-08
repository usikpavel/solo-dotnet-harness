# My Harness 2 — версия харнесса

> Назначение: зафиксировать направление версии 2 харнесса — модульность, отдельные проекты и пакеты,
> bb как единое окно над проектами. Документ задаёт рамки; конкретные изменения — отдельные задачи.
> Состояние сверки: 07.12.2026; ревью пилота `44` — в .

## 1. Зачем версия 2

Версия 1 собрала всё в одном репозитории: правила агента, skills, задачи, worktrees, инструменты `Tools/`
и продукты в `Source Code/`. Для старта это было правильным: один стек, один стиль, общие проверки.

Дальше выросли три вещи, которым тесно в одной куче:

1. **Самостоятельные инструменты.** `serena-proxy` и его бэкенд `serena-dotnet` вынесены в публичный
   репозиторий и пакет `SerenaMcpProxy`: свой репозиторий, свои версии, NuGet/релизы.
2. **Несколько проектов и окон.** Работа идёт в нескольких репозиториях, каждый открыт своим окном
   VS Code; переключение между проектами = переключение окон.
3. **Разные роли слоёв.** Продукт, процесс работы и инфраструктура харнесса развиваются с разной
   скоростью; их границы должны быть явными.

Версия 2 — не «переписать всё». Это разделение границ: харнесс остаётся оркестратором, а зрелые части
уезжают в отдельные проекты и пакеты.

## 2. Что меняется

| Область | Версия 1 | Версия 2 |
|---|---|---|
| Границы | один репозиторий, всё вместе | отдельные публичные проекты/пакеты для самостоятельных частей; харнесс — оркестратор |
| Продукты | `Source Code/<Project>` | без изменений; библиотеки, созревшие для переиспользования, — отдельно |
| Инструменты | `Tools/<имя>` | остаются; самостоятельные — выносятся в свои репозитории/пакеты |
| UI | несколько окон VS Code | bb — единое окно над проектами; редактор — по необходимости |
| Worktree | `Tools/worktree` | без изменений; managed worktrees bb отключены |
| Задачи | `Issues/` + очереди | без изменений; источник истины — файл задачи |
| Публикация | экспорт харнесса | у вынесенных проектов — свои релизы и NuGet; харнесс публикуется отдельно |

**Модель выноса** —  выполнена: `serena-proxy` и `serena-dotnet` живут в публичном
репозитории пакета и публикуются в NuGet как `SerenaMcpProxy`; харнесс ставит глобальный тул и
не держит их исходники. Не каждый `Tools/` нужно выносить: критерий — самостоятельная ценность,
отдельный жизненный цикл и внешний потребитель.

## 3. bb как единое окно над проектами

Главная задача bb в версии 2 — заменить несколько окон VS Code одним окном, в котором видны проекты
и их потоки. Единица работы при этом **не меняется**: задача остаётся задачей, worktree — средой,
thread — сессией агента.

### 3.1. Решения по Worktree

| Решение | Почему |
|---|---|
| Worktree-плагин bb (`environment-git-worktree`) **отключён** в основном профиле | managed worktree — второй владелец дерева: свой путь, ветка `bb/...`, очистка по lifecycle потока, setup-хуки. С `Tools/worktree` это конфликт |
| Задача-поток работает в **существующем worktree** через `project-checkout` (`managed: false`) | путь, ветка, Serena root и очистка остаются у `Tools/worktree` |
| Для существующего task worktree — `--environment "<путь task worktree>"` | CLI принимает unmanaged workspace path; bb создаёт окружение `Project checkout` (`managed: false`), дерево и ветку не трогает |
| Если нужен новый project-checkout — `--environment-provider project-checkout --environment-inputs '{"path":"<путь>"}'` | без `path` провайдер возьмёт checkout проекта, а не task worktree |
| `--provider` — только **агентский** провайдер (`acp-comate`), не environment | `--provider` и `--environment-provider` — разные флаги; `project-checkout` в `bb provider list` отсутствует |
| `managedBranchPrefix = bb/` | если managed worktree когда-то включат снова, ветка явно bb, а не `issue/...` |
| Managed worktrees и warm pool не используются | деревом владеет `Tools/worktree`; при отключённом плагине команда `bb worktree` недоступна |
| `.bb-env-setup.sh`, `.bb-env-teardown.sh`, `.worktreeinclude` — не добавлять | это хуки managed worktree; в issue-репозиториях они не должны запускаться |
| Эксперименты с managed worktrees — отдельный bb profile/data dir (`bb-app --data-dir`, не `bb` CLI) | не возвращают конфликт в основной профиль |
| Thread заголовок `#NNN — <название>`, первый промпт — ссылка на файл задачи | связь потока с задачей видна в списке и истории |
| Один писатель на worktree; review/исследование — read-only | несколько потоков могут делить worktree, но параллельная запись конфликтует |
| Остановить/архивировать поток — **до** `Tools\worktree accept`/`close` | `accept` включает `close` и снимает worktree, в котором живёт поток |

При attach через `--environment <path>` bb не создаёт ветку, не запускает `.bb-env-setup.sh` и не удаляет
дерево. Если явно передать branch-инпут провайдеру `project-checkout`, он может создать ветку — это
отдельный сценарий, не attach.

Полный пример запуска (Windows PowerShell; `bb` — CLI из `~/.bb/bin/bb.cmd`, если не на PATH):

```powershell
$bb = "$env:USERPROFILE\.bb\bin\bb.cmd"
$wt = "<repo>\.<project> worktrees\<NNN>-<slug>"

& $bb thread spawn --project proj_rz4xaneeyi `
  --provider acp-comate `
  --model "deepseek-v4-flash_a8668ea86c3d40e7ad1f8ee45715d447" `
  --environment $wt `
  --title "#44 — bb как единое окно: пилот" `
  --prompt-file (Join-Path $wt "Temp\44-prompt.txt")
```

Модель задавать явно: `auto` из провайдера не принимается `comatecli run -m auto`.

### 3.2. Разделение сущностей

| Сущность | Роль | Владелец | Durable |
|---|---|---|---|
| Проект (bb) | репозиторий в списке bb; группировка потоков | bb | да, пока проект нужен |
| Задача (issue) | что и почему, состояние, критерии | `Tools/issues` | да |
| Worktree | где, изоляция, ветка, Serena root | `Tools/worktree` | да, до закрытия задачи |
| Thread (bb) | кто/как, диалог с агентом | bb | нет, расходуемый |

Схема: **верхнеуровневая :1 worktree; подзадача `NNN.M` — дерево родителя; issue 1:N threads**.
Thread можно потерять или архивировать — задача и worktree остаются. Обратное неверно: делать thread
единицей работы нельзя, иначе появляются два state machine, конфликт очистки worktree и потеря
durable-записи.

В `thread-list` соседние потоки одного worktree по умолчанию свёрнуты (`environmentGrouping = auto`);
раздельно — `bb thread-list prefs set environmentGrouping off`.

### 3.3. Правила и skills в bb-потоке

Проверено на пилоте 44 (07.12.2026):

- **корневой `AGENTS.md` читает сам `comatecli`**: прямой `comatecli run` в worktree 44 ответил `ROOT-441`
  на маркер из корневого `AGENTS.md` — без bb, без `.bb/AGENTS.md`, без dataDir-файла;
- **bb дополнительно инжектит** `<dataDir>/AGENTS.md` и `<workspace>/.bb/AGENTS.md` в поток `acp-comate`
  (probe `WORKSPACE-441 DATADIR-441`);
- `.comate/rules` и `.comate/skills` CLI видит (`comatecli inspect`).

`comatecli inspect` не перечисляет `AGENTS.md`: это не ресурсный список, а контекст, который CLI
подхватывает сам. Вывод: полный `AGENTS.md` уже доступен Comate-потоку через `comatecli`; отдельный
`.bb/AGENTS.md` для его доставки не нужен. `.bb/AGENTS.md` остаётся местом для bb-специфичных инструкций
(если понадобятся), критичные always-apply правила — `.comate/rules/*.mdr`.

### 3.4. Безопасность Comate

`comate-acp` — сторонний адаптер; вердикт  — **yellow**. До изменения вердикта:

- pin версии `comate-acp`, `@agentclientprotocol/sdk`, `jsonc-parser`, `zod`; установка с
  `--ignore-scripts`;
- `comatecli` — глобально на аккаунт, не в каждый проект; `comate-acp` — тоже глобально;
- отдельный OS-пользователь/VM/WSL2, canary-репозиторий, никаких реальных секретов в env;
- egress allowlist: Comate/Baidu, при необходимости npmmirror и Langfuse; остальное deny;
- не включать отладочные логи; чистить `%TEMP%\comate-acp-mcp-*` и `~/.comate-acp/attachments`;
- обновление адаптера — только после diff и повторной проверки.

Подробности по адаптеру — ; по `comatecli` и его bundled-зависимостям — .

## 4. Development Flow (не меняется)

1. Задача — файл в `Issues/`; номер — `issues counter reserve`.
2. Работа — в дереве `<worktrees-root>/<NNN>-<slug>`, ветка `issue/NNN-slug`; создаёт
   `Tools\worktree\run.cmd start <NNN>`. Фактический путь — `Tools\worktree\run.cmd path <NNN>`;
   корень задаётся `appsettings.Local.json` или `--worktrees-root`.
3. Перед каждым вводом автора — `Tools\worktree\run.cmd sync <NNN>` (merge, не rebase).
4. Serena root — корень этого worktree; отдельный корень под bb не создаётся.
5. Коммиты ссылаются на `(#NNN)`. Перед сдачей — `Tools\check\run.cmd` и `issues status --strict`.
   Сдача — `Tools\issues review <NNN>`; после ревью — `Tools\worktree accept <NNN>` (merge + снятие
   дерева; `--done` — файл задачи в `Issues/Done`). `Tools\worktree close <NNN>` — отдельный шаг,
   когда ветка уже влита в `dev`.
6. bb-поток живёт внутри worktree; он не меняет ветку, не создаёт своё дерево и не удаляет чужое.
   Перед `accept`/`close` поток остановить или архивировать.

## 5. Дорожная карта

| Этап | Задача | Что даёт |
|---|---|---|
| 1 | `44` — bb как единое окно над проектами | 2–3 проекта в одном окне; task worktree как `project-checkout`; end-to-end задача |
| 2 | `45` — аудит безопасности `comate-acp` | вердикт и ограничения; без него адаптер не идёт в рабочий harness |
| 3 | `46` — CommandRunner: пороги бездействия и общего предела | зрелый инструмент с понятным lifecycle |
| 4 | `47` — Вынос serena-proxy и serena-dotnet | выполнено: публичный репозиторий и NuGet, харнесс — потребитель |
| 5 | следующие выносы | по критерию самостоятельной ценности, а не «всё подряд» |

Версия 2 не имеет одного «финального» коммита: это серия задач, каждая из которых сохраняет харнесс
рабочим. После `47` появился первый внешний проект, после `44` — единое окно; дальше решаем по фактам.

## 6. Открытые вопросы

1. Видит ли `acp-comate` корневой `AGENTS.md` и `.comate/skills` сам? Если нет — нужны `.bb/AGENTS.md`
   и `.bb/skills`.
2. Можно ли в UI выбрать произвольный path для `Project checkout`? CLI принимает
   `--environment <path>`; UI-поведение не проверялось.
3. Переиспользуется ли environment при повторном `--environment <path>` для второго потока?
   У текущего окружения `environmentProviderInstanceKey = thr_...`; проверить.
4. Где хранится настройка warm worktrees и нужна ли она при отключённом плагине? Через `bb` CLI не видно.
5. Как поднимается отдельный bb profile для экспериментов: через `bb-app --data-dir`, не через `bb` CLI.
6. Какие части выносить после `47`: `issues`? `worktree`? `dotnet-build`? Критерий — внешний потребитель
   и отдельный жизненный цикл.
7. Как публиковать вынесенные пакеты: имена, версии, NuGet, обратная совместимость.
8. Нужен ли `Skills/bb` после пилота `44`; какие правила из этого документа туда перейдут.
9. Остаётся ли `comate-acp` внешним адаптером или позже появляется C#-порт; что решает аудит `45`.
10. Как вынесенные проекты используют Serena и общие skills, не дублируя правила харнесса.

## Ссылки

- [AGENTS.md](../../AGENTS.md) — правила агента и Development Flow.
- [Skills/worktree/SKILL.md](../../Skills/worktree/SKILL.md) — процедура работы с деревьями.
- [Tools/worktree/README.md](../../Tools/worktree/README.md) — владелец task worktree.
- [Docs/README.md](../README.md) — индекс документации.
- [bb — worktrees, setup scripts, teardown scripts](https://github.com/get-bb/bb/blob/main/docs/worktrees.md)
- [bb — configuration](https://github.com/get-bb/bb/blob/main/docs/configuration.md)
- [comate-acp — GitHub](https://github.com/maojindao55/comate-acp)
- 044. Infra — bb как единое окно над проектами: пилот
- 045. Research — Аудит безопасности comate-acp: исходники, зависимости, утечки
- 046. Infra — CommandRunner: пороги бездействия и общего предела
- 047. Infra — Вынос serena-proxy и serena-dotnet в отдельный публичный репозиторий и NuGet
