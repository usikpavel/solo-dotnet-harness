@echo off
rem issues: глобальный .NET tool IssuesMcp; обёртка задаёт корень репозитория (see README.md).
setlocal
for %%I in ("%~dp0..\..") do set "ROOT=%%~fI"
set "ISSUES_REPO=%ROOT%"
where issues >nul 2>nul
if errorlevel 1 (
  echo issues: глобальный инструмент не найден. Установите: dotnet tool install -g IssuesMcp
  exit /b 1
)
issues %* & call exit /b %%ERRORLEVEL%%
