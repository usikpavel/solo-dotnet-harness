@echo off
rem worktree: операции с деревьями задач; глобальный .NET tool IssueWorktree (see README.md).
setlocal
for %%I in ("%~dp0..\..") do set "ROOT=%%~fI"
set "WORKTREE_REPO=%ROOT%"
where issue-worktree >nul 2>nul
if errorlevel 1 (
  echo issue-worktree: глобальный инструмент не найден. Установите: dotnet tool install -g IssueWorktree
  exit /b 1
)
issue-worktree %* & call exit /b %%ERRORLEVEL%%
