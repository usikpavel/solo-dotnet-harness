@echo off
rem text-eol -> textkit eol (совместимость, see README.md).
setlocal
"%~dp0..\text\run.cmd" eol %* & call exit /b %%ERRORLEVEL%%
