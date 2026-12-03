@echo off
chcp 65001 >nul
rem UpdateUpstream: обновление вендоренного upstream/ (see README.md).
rem Сборку и актуальность бинарника проверяет Tools\tool-run.
setlocal
set "PLATFORM="
for %%I in ("%~dp0..\..\..") do set "ROOT=%%~fI"
rem Без call: аргументы не проходят повторный разбор, % в них сохраняется.
"%ROOT%\Tools\tool-run\run.cmd" "%~dp0." -- %* & call exit /b %%ERRORLEVEL%%
