@echo off
rem fetch-source -> textkit fetch (совместимость, see README.md).
rem Каталог .out по умолчанию задаёт Tools\text\run.cmd.
setlocal
"%~dp0..\text\run.cmd" fetch %* & call exit /b %%ERRORLEVEL%%
