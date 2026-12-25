@echo off
rem md -> textkit md (совместимость, see README.md).
rem Соглашения харнесса (корень дерева, архивные каталоги) передаёт Tools\text\run.cmd.
setlocal
"%~dp0..\text\run.cmd" md %* & call exit /b %%ERRORLEVEL%%
