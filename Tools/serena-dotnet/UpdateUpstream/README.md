# UpdateUpstream — обновление вендоренного `upstream/`

Перенос `Tools/serena-dotnet/update.ps1` на C# (задача 22). Шаги те же:

1. читает пин из `UPSTREAM.md`;
2. клонирует upstream на пин и накладывает наше дерево `upstream/`;
3. снимает дельту `git diff --cached` — это наш патч;
4. клонирует `--ref` и применяет дельту; при конфликте `upstream/` не меняется,
   дельта сохраняется в `.out/update-conflict.patch`;
5. зеркально синхронизирует результат в `upstream/`.

## Запуск

```cmd
Tools\serena-dotnet\UpdateUpstream\run.cmd --ref <ref>
Tools\serena-dotnet\UpdateUpstream\run.cmd --ref <ref> --dry-run
Tools\serena-dotnet\run.cmd update-upstream --ref <ref>
```

Параметры:

| Параметр | Что делает |
|---|---|
| `--ref <ref>` (он же `-Ref`) | коммит, тег или ветка upstream, на которую обновляемся |
| `--dry-run` (он же `-DryRun`) | собрать и показать дельту, ничего не менять |
| `--root <каталог>` | каталог `serena-dotnet` с `upstream/` и `UPSTREAM.md`; по умолчанию ищется от сборки вверх |
| `--url <url>` | репозиторий upstream; по умолчанию GitHub клона |

После успешного обновления: `Tools\serena-dotnet\run.cmd build`, `run.cmd test`, `run.cmd selftest`
и обновить пин в `UPSTREAM.md` на новый ref.

Тесты — `UpdateUpstream.Tests` на временных локальных git-репозиториях: дельта, конфликт, `--dry-run`.
