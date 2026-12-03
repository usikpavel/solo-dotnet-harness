@echo off
rem ps-utf8-bom: перевод файлов в UTF-8 с BOM (see README.md).
rem Сборку и актуальность бинарника проверяет Tools\tool-run.
setlocal
for %%I in ("%~dp0..\..") do set "ROOT=%%~fI"
rem Без call: аргументы не проходят повторный разбор, % в них сохраняется.
"%ROOT%\Tools\tool-run\run.cmd" "%~dp0." -- %* & call exit /b %%ERRORLEVEL%%
