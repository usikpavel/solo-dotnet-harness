# sshjobs

Долгие SSH-команды: локальный HTTP MCP-сервис и веб-панель. Инструмент — глобальный .NET tool `SshJobs`
из NuGet; `run.cmd` в этом каталоге — тонкая обёртка, исходников здесь нет.

## Установка и обновление

```cmd
dotnet tool install -g SshJobs --version 0.1.0
dotnet tool update -g SshJobs
```

Проверка: `sshjobs --version`. Исходники и полная документация — [usikpavel/sshjobs](https://github.com/usikpavel/sshjobs).

## Обёртка

`run.cmd` задаёт пути проекта и вызывает `sshjobs %*`:

- `SSHJOBS_CONFIG` — `.sshjobs\hosts.json`, если не задан;
- `SSHJOBS_MCP_CONFIG` — `.comate\mcp.json` (self-nudge);
- `SSHJOBS_LOG` — `Temp\sshjobs.log`;
- `SSHJOBS_PORT` — из окружения; по умолчанию 9179. Порт проекта задаёт задача VS Code
  в `.vscode/tasks.json` (`options.env.SSHJOBS_PORT`), тот же порт — в `.comate/mcp.json`.

```cmd
Tools\sshjobs\run.cmd            # сервис в фореграунде, панель открывается сама
Tools\sshjobs\run.cmd selftest   # самопроверка SSH
Tools\sshjobs\run.cmd exec "hostname"
Tools\sshjobs\run.cmd --help
```

Команды (`ssh_exec`, `ssh_start`, `ssh_status`, `ssh_tail`, `ssh_grep`, `ssh_wait`, `ssh_kill`,
`ssh_jobs`, `ssh_cleanup`) и устройство — в README репозитория инструмента.

## Файлы проекта

`hosts.json` и `known_hosts` живут в `.sshjobs/` проекта; ключи — там, куда указывает конфиг.
Относительные пути в `hosts.json` считаются от каталога `hosts.json`. MCP-регистрация — `.comate/mcp.json`;
задача запуска — `.vscode/tasks.json`.

Каталог `Tools/sshjobs` принадлежит снимку харнесса: `harness-update` удаляет из него файлы, которых
нет в снимке. Поэтому конфиг проекта лежит вне него.

## Для разработки инструмента

Исходников здесь нет: код, тесты и релизы — в публичном репозитории `sshjobs`. Правка инструмента —
задача в том репозитории, затем новая версия в NuGet и `dotnet tool update -g SshJobs`.
