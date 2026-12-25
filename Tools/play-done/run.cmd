@echo off
rem play-done: plays the completion sound (default Tools\Done.mp3).
rem Сборку и актуальность бинарника проверяет Tools\tool-run.
setlocal
for %%I in ("%~dp0..\..") do set "ROOT=%%~fI"
set "MODE="
set "SOUND=%~dp0..\Done.mp3"
if /I "%~1"=="--hook" set "MODE=--hook"
if /I "%~1"=="--hook" if not "%~2"=="" set "SOUND=%~2"
if /I not "%~1"=="--hook" if not "%~1"=="" set "SOUND=%~1"
call "%ROOT%\Tools\tool-run\run.cmd" "%~dp0." -- %MODE% "%SOUND%" & call exit /b %%ERRORLEVEL%%
