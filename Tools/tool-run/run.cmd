@echo off
chcp 65001 >nul
setlocal DisableDelayedExpansion
rem merge может заменить этот файл, пока он работает (задача 20): дальше исполняется временная копия.
if "%TOOLRUN_SELF_COPY%"=="1" goto launcher
rem Корень считаем до копирования: у копии %~dp0 — это %TEMP%.
for %%I in ("%~dp0..\..") do set "TOOLRUN_SELF_COPY_ROOT=%%~fI"
set "TOOLRUN_SELF_COPY=1"
rem Имя копии — версия файла (время и размер): та же версия переиспользуется, а подмена исходника
rem мержем и параллельные запуски готовую копию не ломают. Копии живут в %TEMP% по одной на версию.
set "TOOLRUN_STAMP=%~t0"
set "TOOLRUN_STAMP=%TOOLRUN_STAMP: =%"
set "TOOLRUN_STAMP=%TOOLRUN_STAMP:.=%"
set "TOOLRUN_STAMP=%TOOLRUN_STAMP::=%"
set "TOOLRUN_STAMP=%TOOLRUN_STAMP:,=%"
set "TOOLRUN_STAMP=%TOOLRUN_STAMP:/=%"
set "TOOLRUN_SELF_COPY_FILE=%TEMP%\tool-run-launcher-%TOOLRUN_STAMP%-%~z0.cmd"
if exist "%TOOLRUN_SELF_COPY_FILE%" goto run_copy
rem Пишем в .new и переименовываем: соседний процесс не увидит полузаписанную копию.
copy /y "%~f0" "%TOOLRUN_SELF_COPY_FILE%.new" >nul 2>&1
if errorlevel 1 (
  echo [tool-run] не удалось скопировать запускатор во временный файл
  exit /b 1
)
move /y "%TOOLRUN_SELF_COPY_FILE%.new" "%TOOLRUN_SELF_COPY_FILE%" >nul 2>&1
if errorlevel 1 (
  echo [tool-run] не удалось переименовать копию запускатора
  exit /b 1
)

:run_copy
rem Дальше — одна строка: после вызова cmd не читает этот файл (его могли заменить).
rem Без call: аргументы не проходят повторный разбор, % в них сохраняется; код возврата наследуется.
"%TOOLRUN_SELF_COPY_FILE%" %* & call exit /b %%ERRORLEVEL%%

:launcher
rem Запускатор собирает сам себя: exe нет — собрать; exe есть, но отстал от исходников — тоже собрать.
rem Если пересобрать не удалось (файл занят долгоживущим процессом, ошибка сборки) — явная ошибка и код 1:
rem старую сборку не запускаем (задача 49).
rem Самосборка идёт под lock-каталогом в %TEMP% (задача 17): два одновременных запуска — задачи
rem «Serena MCP» и «Просмотр задач» при старте студии — не собирают tool-run параллельно.
set "PLATFORM="
set "ROOT=%TOOLRUN_SELF_COPY_ROOT%"
if not defined ROOT for %%I in ("%~dp0..\..") do set "ROOT=%%~fI"
rem Переменные копии-запускателя не наследуем дочерним процессам (задача 95.8): иначе запускатор
rem другого дерева (экспорт, тест) примет себя за копию и возьмёт чужой корень.
set "TOOLRUN_SELF_COPY="
set "TOOLRUN_SELF_COPY_ROOT="
set "TOOLRUN_STAMP="
set "TOOLRUN_SELF_COPY_FILE="
set "PROJ=%ROOT%\Tools\tool-run\ToolRun\ToolRun.csproj"
set "EXE=%ROOT%\Tools\tool-run\ToolRun\bin\Release\net10.0\tool-run.exe"
rem Проверки запускают инструменты с TOOLRUN_NOBUILD=1: самосборка запускатора им не нужна
rem и опасна — сборка поверх работающего tool-run ждёт занятый Tools.Common.dll (задача 186.3.6.5.1).
if "%TOOLRUN_NOBUILD%"=="1" goto run
if exist "%EXE%" (
  "%EXE%" self-check >nul 2>&1
  if not errorlevel 1 goto run
)

rem Ключ lock — путь корня репозитория в виде имени каталога: у каждой копии репозитория свой lock.
set "KEY=%ROOT%"
set "KEY=%KEY::=%"
set "KEY=%KEY:\=-%"
set "KEY=%KEY: =_%"
set "LOCK=%TEMP%\myl-toolrun-%KEY%.lock"

call :take_lock
if errorlevel 2 goto build_unlocked
if not errorlevel 1 goto build_self
if exist "%EXE%" echo [tool-run] exe устарел - сборка идёт в другом процессе, жду
if not exist "%EXE%" echo [tool-run] not built - сборка идёт в другом процессе, жду
set "WAITED=0"
:wait_loop
ping -n 2 127.0.0.1 >nul
set /a WAITED+=1
call :take_lock
if errorlevel 2 goto build_unlocked
if not errorlevel 1 goto build_self
if %WAITED% lss 30 goto wait_loop
if not exist "%EXE%" goto wait_missing
"%EXE%" self-check >nul 2>&1
if not errorlevel 1 goto run
echo [tool-run] сборка в другом процессе идёт дольше 30 с - exe устарел, запуск остановлен, повторите позже
exit /b 1
:wait_missing
rem exe нет — запускать нечего: ждём, пока lock не снимет сторожевой таймаут
ping -n 2 127.0.0.1 >nul
call :take_lock
if errorlevel 2 goto build_unlocked
if not errorlevel 1 goto build_self
goto wait_missing

:build_self
rem lock наш: другой процесс мог уже собрать свежий exe — тогда второй сборки не нужно
if not exist "%EXE%" goto build_now
"%EXE%" self-check >nul 2>&1
if errorlevel 1 goto build_now
call :release_lock
goto run

:build_now
if exist "%EXE%" echo [tool-run] exe устарел - пересобираю
if not exist "%EXE%" echo [tool-run] not built - building...
dotnet build "%PROJ%" -c Release -nologo -v:q -p:CopyRetryCount=0
set "BUILD_CODE=%ERRORLEVEL%"
call :release_lock
if "%BUILD_CODE%"=="0" goto run
:build_failed
echo [tool-run] пересобрать не удалось (код %BUILD_CODE%) - exe устарел, запуск остановлен
exit /b 1

:build_unlocked
rem lock создать нельзя (длинный путь, права) — собираем без сериализации
echo [tool-run] lock недоступен - собираю без него
if exist "%EXE%" echo [tool-run] exe устарел - пересобираю
if not exist "%EXE%" echo [tool-run] not built - building...
dotnet build "%PROJ%" -c Release -nologo -v:q -p:CopyRetryCount=0
set "BUILD_CODE=%ERRORLEVEL%"
if not "%BUILD_CODE%"=="0" goto build_failed
goto run

:take_lock
rem 0 — lock наш, 1 — занят, 2 — каталог lock создать нельзя
mkdir "%LOCK%" 2>nul
if not errorlevel 1 goto lock_acquired
rem каталог не создан и по этому пути не каталог — lock недоступен, собираем без него
if not exist "%LOCK%\" exit /b 2
rem занят: сборщик мог упасть, оставив каталог, — lock старше 5 минут снимаем
call :lock_age
if %AGE% leq 5 exit /b 1
rmdir /s /q "%LOCK%" 2>nul
if exist "%LOCK%" exit /b 1
mkdir "%LOCK%" 2>nul
if errorlevel 1 exit /b 1
:lock_acquired
> "%LOCK%\started" echo %TIME%
exit /b 0

:release_lock
rmdir /s /q "%LOCK%" 2>nul
exit /b

:lock_age
rem Возраст lock в минутах; -1 — возраст неизвестен (нет отметки, не разобрали время): не снимаем.
set "AGE=-1"
if not exist "%LOCK%\started" exit /b
set "START="
set /p "START="<"%LOCK%\started"
if not defined START exit /b
call :minute_of_day "%START%"
set "START_MINUTE=%MINUTE%"
if "%START_MINUTE%"=="-1" exit /b
call :minute_of_day "%TIME%"
if "%MINUTE%"=="-1" exit /b
set /a AGE=%MINUTE%-%START_MINUTE%
if %AGE% lss 0 set /a AGE+=1440
exit /b

:minute_of_day
rem %~1 — время в формате %TIME% (HH:MM:SS,cc) -> %MINUTE% (0..1439); не разобрали — -1.
set "MINUTE=-1"
set "HOUR="
set "MINS="
for /f "tokens=1,2 delims=:," %%a in ("%~1") do (
  set "HOUR=%%a"
  set "MINS=%%b"
)
if not defined HOUR exit /b
if not defined MINS exit /b
set "HOUR=%HOUR: =%"
set "MINS=%MINS: =%"
if not defined HOUR exit /b
if not defined MINS exit /b
set "DIGITS=%HOUR%%MINS%"
for /f "delims=0123456789" %%x in ("%DIGITS%") do exit /b
if "%HOUR:~1%"=="" set "HOUR=0%HOUR%"
if "%MINS:~1%"=="" set "MINS=0%MINS%"
set /a MINUTE=1%HOUR%*60+1%MINS%-6100
exit /b

:run
"%EXE%" %* & call exit /b %%ERRORLEVEL%%
