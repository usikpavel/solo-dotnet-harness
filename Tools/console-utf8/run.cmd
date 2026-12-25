@echo off
rem console-utf8 -> textkit decode|suspect|run (совместимость, see README.md).
rem Без подкоманды — textkit run; каталог .out по умолчанию задаёт Tools\text\run.cmd.
setlocal
if /i "%~1"=="decode" goto forward
if /i "%~1"=="suspect" goto forward
if "%~1"=="--help" goto help
if "%~1"=="-h" goto help
if /i "%~1"=="help" goto help
"%~dp0..\text\run.cmd" run %* & call exit /b %%ERRORLEVEL%%
:forward
"%~dp0..\text\run.cmd" %* & call exit /b %%ERRORLEVEL%%
:help
"%~dp0..\text\run.cmd" --help & call exit /b %%ERRORLEVEL%%
