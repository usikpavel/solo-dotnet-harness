@echo off
rem console-utf8: captures command output to UTF-8 files (see README.md).
rem Сборку и актуальность бинарника проверяет Tools\tool-run.
setlocal
for %%I in ("%~dp0..\..") do set "ROOT=%%~fI"
set "CONSOLE_UTF8_HOME=%ROOT%\Tools\console-utf8"
"%ROOT%\Tools\tool-run\run.cmd" "%~dp0." -- %* & call exit /b %%ERRORLEVEL%%
