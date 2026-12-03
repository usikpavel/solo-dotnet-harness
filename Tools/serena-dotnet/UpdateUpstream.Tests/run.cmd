@echo off
chcp 65001 >nul
setlocal
rem Платформу сбрасываем: в Comate задан PLATFORM=saas, для этого проекта он не нужен.
set "PLATFORM="
cd /d "%~dp0"
dotnet test "%~dp0UpdateUpstream.Tests.csproj" -c Release --nologo -- %* & call exit /b %%ERRORLEVEL%%
