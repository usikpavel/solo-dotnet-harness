# play-done

Проигрывает звук завершения ответа агента — по умолчанию `Tools/Done.mp3`.
В режиме `sound: hook` его запускает `Stop`-хук Comate; в режиме `sound: agent` — агент последним действием хода.

## Запуск

```
run.cmd                 # Tools\Done.mp3, синхронно
run.cmd <файл.mp3>      # другой файл
run.cmd --hook          # режим Stop-хука: звук в фоне, всегда код 0
run.cmd --hook <файл>   # то же с другим файлом
```

Обычный режим печатает `OK: Done.mp3, 1933 ms`. Процесс живёт, пока звук не доиграет, поэтому
вызывать инструмент напрямую надо синхронно. Фоном (`run_in_background`) не запускать: уведомление о
завершении фоновой задачи приходит агенту новым ходом.

`run.cmd` при первом запуске сам собирает проект.

## Режим Stop-хука

`--hook` нужен для хука Comate на событие `Stop`. В этом режиме инструмент:

- берёт корень workspace из переменной `WORKSPACE_DIR` или поля `cwd` JSON со stdin;
- если есть файл `Temp/play-done.mute`, удаляет его и выходит с кодом `0` без звука — так работает
  просьба автора «без звука»;
- запускает проигрывание отдельным процессом и сразу выходит с кодом `0`;
- любые ошибки проглатывает и всегда возвращает `0`: для `Stop` код `2` означает `decision: block`,
  и ход агента продолжился бы вместо завершения.

## Хук Comate

Режим звука задан полем `sound` в `.solodotnetharness/harness.json`: `hook` — звук играет `Stop`-хук
Comate, агент `play-done` не запускает; `agent` — агент запускает `play-done` последним действием (как
раньше); `off` — звук выключен. Поля нет — считается `agent`.

Comate 4.17.0 поддерживает хуки на события `SessionStart`, `SessionEnd`, `UserPromptSubmit`,
`PreToolUse`, `PostToolUse`, `PostToolUseFailure`, `Stop`. Нас интересует `Stop` — штатное завершение
хода агента.

Готовый фрагмент — в [hooks.example.json](hooks.example.json). Его кладут в проектный
`.comate/hooks.json` (рекомендуется: едет с проектом, им управляет `harness-update`). Личный
`~/.comate/hooks.json` (Windows: `%USERPROFILE%\.comate\hooks.json`) — только для проектов вне
харнесса; не добавляйте оба сразу — звук прозвучит дважды. Если файл уже есть — добавьте событие
`Stop`, не затирая другие хуки.

```json
{
  "hooks": {
    "Stop": [
      {
        "hooks": [
          {
            "type": "command",
            "command": "if exist \"%WORKSPACE_DIR%\\Tools\\play-done\\run.cmd\" call \"%WORKSPACE_DIR%\\Tools\\play-done\\run.cmd\" --hook & exit /b 0",
            "timeout": 60
          }
        ]
      }
    ]
  }
}
```

Команда выполняется через `cmd.exe` с рабочей папкой — корнем workspace; `WORKSPACE_DIR` задан
хуком. `if exist` пропускает проекты без инструмента, `& exit /b 0` гарантирует код `0` даже при
сбое сборки или запуска.

`harness-update` читает `sound`: при `hook` добавляет или сливает `Stop`-хук из `hooks.example.json` в
`.comate/hooks.json` и поправляет старую строку в `AGENTS.md`; при `agent`/`off` убирает наш `Stop`-хук;
если поля `sound` нет — печатает задание агенту выбрать режим. При первом запуске `onboarding.md`
предлагает пользователю выбрать режим.

## Устройство

`PlayDone/PlayDone.csproj`, `PlayDone/Program.cs`, `PlayDone/Features/Hook/HookMode.cs` и
`PlayDone.Tests/` — обычный компилируемый проект .NET 10 (не file-based app) в раскладке solution.
Играет NAudio (`Mp3FileReader` + `WaveOutEvent`), аргументы разбирает `System.CommandLine`.

```powershell
dotnet build .\Tools\play-done\play-done.slnx -c Release
```

Тесты:

```cmd
Tools\play-done\PlayDone.Tests\run.cmd
```

`Mp3FileReader`, а не `AudioFileReader`: второй сам выбирает ридер и на mp3 уходит в
`MediaFoundationReader`, которому нужен встроенный COM (в прежнем file-based app его приходилось
включать через `#:property BuiltInComInteropSupport=true`). `Mp3FileReader` идёт через ACM-декодер системы
(`l3codeca.acm`) — чистый P/Invoke, без COM и без лишнего флага. Плата — понимает только mp3.

## Почему не MCI и не WPF MediaPlayer

Проверено на тестовой машине (Windows 10 Pro 22H2, build 19045): **Windows Media Player удалён**
(`wmp.dll` нет ни в `System32`, ни в `Program Files`).

- MCI (`mciSendString`, `type mpegvideo`) — код 266, «не удалось загрузить драйвер устройства»;
- WPF `MediaPlayer` (`PresentationCore`) — «Windows Media Player version 10 or later is required».

NAudio работает: mp3 декодирует ACM-кодек системы.

## Почему не ManagedBass

Проверяли и отклонили: NuGet-пакет — только обёртка, нативную `bass.dll` надо качать с un4seen
отдельно и держать в репозитории (`#:package ManagedBass@4.0.2` → `DllNotFoundException: Unable to
load DLL 'bass'`), плюс BASS бесплатен только для некоммерческого использования.
