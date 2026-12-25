# serena-proxy — обёртка над глобальным SerenaMcpProxy

Прокси MCP к Serena больше не собирается в харнессе. Он ставится глобальным .NET-тулом из nuget.org,
а `run.cmd` остаётся тонкой обёрткой с прежним контрактом команд, портов и `root`.

## Установка и обновление

Установка:

```powershell
dotnet tool install -g SerenaMcpProxy
serena-mcp-proxy --version
```

Обновление — сначала остановите прокси и его инстансы Serena, иначе старый пакет занят:

```powershell
serena-mcp-proxy stop --all
Get-Process serena-mcp-proxy -ErrorAction SilentlyContinue | Stop-Process -Force
dotnet tool update -g SerenaMcpProxy
serena-mcp-proxy --version
```

Пока запущен процесс `serena-mcp-proxy` или инстанс Serena, `dotnet tool update -g` падает с
`Failed to uninstall tool package 'serenamcpproxy': Access to the path '<профиль>\.dotnet\tools\.store\serenamcpproxy\<версия>' is denied`.
`stop --all` гасит все инстансы Serena на машине, включая чужие деревья; процесс прокси закрывает
задача VS Code «Serena MCP» или команда выше. После обновления запустите прокси снова: задача
`runOn: folderOpen` поднимает его при открытии окна, либо запустите вручную по команде из раздела
«Запуск». Работающий процесс остаётся старой версии до перезапуска.

Пакет: [SerenaMcpProxy](https://www.nuget.org/packages/SerenaMcpProxy)
Исходники и MCP Registry — по ссылкам со страницы пакета.

## Запуск

HTTP-режим — у каждого проекта свой порт:

```cmd
Tools\serena-proxy\run.cmd --transport http --port 9182 --first-port 9183 --root "<repo>"
```

Порт проекта фиксируется в `.vscode/tasks.json` и `.comate/mcp.json`; они должны совпадать. Один
проект — один прокси и один пул инстансов. Общий прокси на несколько проектов — только явный выбор.

`root` обязателен в каждом `tools/call` и служит ключом инстанса. Несколько окон одного проекта
делят один прокси: второе окно получит «порт занят» и подключится к первому.

stdio-режим: клиент запускает `Tools\serena-proxy\run.cmd` сам; `root` в каждом вызове всё равно
обязателен.

## Команды

| Команда | Что делает |
|---|---|
| `status` | Живые инстансы: порт, pid, память, корень. |
| `ensure "<путь>"` | Поднять инстанс для корня (прогрев), печатает порт. |
| `stop "<путь>"` | Погасить инстанс корня. |
| `stop --all` | Погасить все живые инстансы на машине — и чужих задач тоже. |
| `restart "<путь>"` | Погасить и поднять заново — перечитать модель проектов. |
| `prune [--dry-run]` | Убрать из конфига Serena пути, которых нет на диске. |
| `nudge` | Переподключить Comate вручную. |

Примеры:

```cmd
Tools\serena-proxy\run.cmd status
Tools\serena-proxy\run.cmd ensure "D:\work\my-repo"
Tools\serena-proxy\run.cmd stop --all
```

## Логи и здоровье

- Логи: `%LOCALAPPDATA%\serena-mcp-proxy\logs`; `SERENA_PROXY_LOG` переопределяет путь.
- HTTP: `http://localhost:<порт проекта>/health`; инструмент `serena_health` — состояние инстанса для `root`.
- `serena-mcp-proxy --version` — установленная версия.

## Где исходники и тесты

Источник, тесты и release-workflow — в публичном репозитории пакета.
В харнессе нет `serena-proxy.csproj`, `serena-dotnet` и `UpdateUpstream`: пакет уже содержит
`Serena.DotNet` 0.7.2. Сборка и тесты прокси в харнессе не запускаются.
