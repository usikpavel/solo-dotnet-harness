# Tools.Common

Два слоя, отдельного `run.cmd` нет — библиотеки подключаются проектами инструментов:

- `Tools.Common` — переносимый общий код: запуск внешних команд (`CommandRunner.RunAsync`), логирование,
  работа с git и текстом, поиск корня по заданному маркеру. Не знает соглашений харнесса: пути и маркеры
  передаёт вызывающий код.
- `Harness` (`Tools.Harness`) — соглашения харнесса: `HarnessSettings` (`.solodotnetharness/harness.json`),
  `BaseBranchResolver`, `HarnessRepo` (поиск корня дерева харнесса), `TreeJob` (job object Windows) и
  `HarnessToolRunner` (запуск `run.cmd` инструментов `Tools/`). Зависит только от `Tools.Common`.
