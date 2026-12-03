@echo off
chcp 65001 >nul
setlocal
rem Сброс переменной окружения: в Comate приходит PLATFORM=saas, иначе сборка идёт не в ту конфигурацию.
set "PLATFORM="
rem global.json каталога выбирает раннер тестов (MTP) для dotnet test; из корня репозитория это не работает.
cd /d "%~dp0"
dotnet test "%~dp0Md.Tests.csproj" -c Release --nologo -- %* & call exit /b %%ERRORLEVEL%%
