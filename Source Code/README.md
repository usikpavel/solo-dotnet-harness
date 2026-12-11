# Source Code

Главный solution проекта задан в `.solodotnetharness/harness.json` (поле `solution`). Каталог solution — корень кода:
`Tools/dotnet-build` (`all`, `test --list`, поиск проектов), `Tools/worktree` и `Tools/serena-proxy`
читают этот путь. По умолчанию — `Source Code/Source Code.slnx`, корень — `Source Code/`.

В шаблоне файл пустой — это нормально: проектов ещё нет. `worktree start`/`sync` собирают
пустой solution (код 0, предупреждение NuGet «Unable to find a project to restore»); первая
кодовая задача добавляет проект и тест, после чего сборка становится содержательной.

Добавить проект:

```cmd
dotnet sln "Source Code.slnx" add "Source Code/<Проект>/<Проект>.csproj"
```

Если у вас уже есть главный solution в своём каталоге (например, `src/Product.slnx`), впишите путь в
`.solodotnetharness/harness.json`; корень кода станет `src/`, шаблонный `Source Code/` удалите. Если проекты остаются в
`Source Code/`, каталог не удаляйте. Не оставляйте второй главный solution рядом.
