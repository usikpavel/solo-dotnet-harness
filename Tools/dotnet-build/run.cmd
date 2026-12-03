@echo off
rem dotnet-build: build and test the solution (see README.md).
rem Сборку и актуальность бинарника проверяет Tools\tool-run.
setlocal
for %%I in ("%~dp0..\..") do set "ROOT=%%~fI"
set "DOTNET_BUILD_HOME=%ROOT%\Tools\dotnet-build"
rem Без call: аргументы не проходят повторный разбор, % в них сохраняется.
"%ROOT%\Tools\tool-run\run.cmd" "%~dp0." -- %* & call exit /b %%ERRORLEVEL%%
