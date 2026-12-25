@echo off
rem ps-utf8-bom -> textkit bom (совместимость, see README.md).
setlocal
"%~dp0..\text\run.cmd" bom %* & call exit /b %%ERRORLEVEL%%
