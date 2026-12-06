# play-done

Проигрывает звук завершения ответа агента — по умолчанию `Tools/Done.mp3`.

## Запуск

```
run.cmd                 # Tools\Done.mp3
run.cmd <файл.mp3>      # другой файл
```

Печатает `OK: Done.mp3, 1933 ms`. Процесс живёт, пока звук не доиграет, поэтому вызывать инструмент
надо синхронно (ответ ждёт ~2 с). Фоном (`run_in_background`) не запускать: уведомление о завершении фоновой задачи приходит агенту новым ходом, он снова играет звук — цикл.

`run.cmd` при первом запуске сам собирает проект.

## Устройство

`PlayDone.csproj` + `Program.cs` — обычный компилируемый проект .NET 10 (не file-based app).
Играет NAudio (`Mp3FileReader` + `WaveOutEvent`), аргумент разбирает `System.CommandLine`.

```powershell
dotnet build .\Tools\play-done\PlayDone.csproj -c Release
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
