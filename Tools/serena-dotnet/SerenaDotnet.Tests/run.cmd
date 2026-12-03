@echo off
chcp 65001 >nul
setlocal
rem Платформу сбрасываем: в Comate задан PLATFORM=saas, для этого проекта он не нужен.
set "PLATFORM="
for %%I in ("%~dp0..\..\..") do set "ROOT=%%~fI"
rem Тесту нужен собранный сервер клона: его собирает run.cmd самого инструмента.
call "%ROOT%\Tools\serena-dotnet\run.cmd" build || exit /b 1
rem global.json каталога инструмента выбирает раннер тестов по текущему каталогу, поэтому переходим в свой.
cd /d "%~dp0"
dotnet test "%~dp0SerenaDotnet.Tests.csproj" -c Release --nologo -- %* & call exit /b %%ERRORLEVEL%%
