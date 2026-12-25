@echo off
chcp 65001 >nul
setlocal
rem Платформу сбрасываем: в Comate задан PLATFORM=saas, для этого проекта он не нужен.
set "PLATFORM="
rem global.json каталога выбирает раннер тестов по текущему каталогу, поэтому переходим в свой.
cd /d "%~dp0"
dotnet test "%~dp0Tools.Harness.Tests.csproj" -c Release --nologo -- %* & call exit /b %%ERRORLEVEL%%
