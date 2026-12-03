@echo off
rem status: состояние задач, деревьев и Serena одной командой (see README.md).
rem Сборку и актуальность бинарника проверяет Tools\tool-run.
setlocal
for %%I in ("%~dp0..\..") do set "ROOT=%%~fI"
rem Без call: аргументы не проходят повторный разбор, % в них сохраняется.
"%ROOT%\Tools\tool-run\run.cmd" "%~dp0." -- %* & call exit /b %%ERRORLEVEL%%
