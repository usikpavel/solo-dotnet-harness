@echo off
rem textkit: один вход для текстовых утилит харнесса (see README.md).
rem Глобальный .NET tool TextKit; обёртка передаёт соглашения харнесса.
setlocal
for %%I in ("%~dp0..\..") do set "ROOT=%%~fI"
where textkit >nul 2>nul
if errorlevel 1 (
  echo textkit: глобальный инструмент не найден. Установите: dotnet tool install -g TextKit
  exit /b 1
)

if /i "%~1"=="md" goto md
if /i "%~1"=="fetch" goto fetch
if /i "%~1"=="decode" goto console
if /i "%~1"=="suspect" goto console
if /i "%~1"=="run" goto run

textkit %* & call exit /b %%ERRORLEVEL%%

:md
rem md links: корень — дерево обёртки, архивные каталоги харнесса исключаются.
set "EXCLUDES=--exclude "Issues/Done" --exclude "Issues/Backlog" --exclude "Issues/Declined" --exclude "Issues/Delayed" --exclude "RnD/" --exclude "Temp/""
set "HAS_ROOT="
:md_scan
if "%~1"=="" goto md_scanned
set "ARG=%~1"
if /i "%ARG%"=="--root" set "HAS_ROOT=1"
if /i "%ARG:~0,7%"=="--root=" set "HAS_ROOT=1"
shift
goto md_scan
:md_scanned
if defined HAS_ROOT goto md_plain
textkit %* --root "%ROOT%" %EXCLUDES% & call exit /b %%ERRORLEVEL%%
:md_plain
textkit %* %EXCLUDES% & call exit /b %%ERRORLEVEL%%

:fetch
rem fetch: по умолчанию пишет в прежний .out; явные -o/--out/--out-dir не перекрываются.
set "HAS_OUT="
:fetch_scan
if "%~1"=="" goto fetch_scanned
set "ARG=%~1"
if /i "%ARG%"=="--out" set "HAS_OUT=1"
if /i "%ARG%"=="-o" set "HAS_OUT=1"
if /i "%ARG%"=="--out-dir" set "HAS_OUT=1"
if /i "%ARG:~0,6%"=="--out=" set "HAS_OUT=1"
if /i "%ARG:~0,3%"=="-o=" set "HAS_OUT=1"
if /i "%ARG:~0,10%"=="--out-dir=" set "HAS_OUT=1"
shift
goto fetch_scan
:fetch_scanned
if defined HAS_OUT goto fetch_plain
textkit %* --out-dir "%ROOT%\Tools\fetch-source\.out" & call exit /b %%ERRORLEVEL%%
:fetch_plain
textkit %* & call exit /b %%ERRORLEVEL%%

:console
rem decode и suspect: stdout.txt и suspect.txt — в прежний .out.
set "HAS_OUTDIR="
:console_scan
if "%~1"=="" goto console_scanned
set "ARG=%~1"
if /i "%ARG%"=="--out-dir" set "HAS_OUTDIR=1"
if /i "%ARG:~0,10%"=="--out-dir=" set "HAS_OUTDIR=1"
shift
goto console_scan
:console_scanned
if defined HAS_OUTDIR goto console_plain
textkit %* --out-dir "%ROOT%\Tools\console-utf8\.out" & call exit /b %%ERRORLEVEL%%
:console_plain
textkit %* & call exit /b %%ERRORLEVEL%%

:run
rem run: --out-dir идёт перед чужой командной строкой — её разбирает textkit run.
shift
set "REST="
:run_collect
if "%~1"=="" goto run_go
set "REST=%REST% "%~1""
shift
goto run_collect
:run_go
textkit run --out-dir "%ROOT%\Tools\console-utf8\.out" %REST% & call exit /b %%ERRORLEVEL%%
