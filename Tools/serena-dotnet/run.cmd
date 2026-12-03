@echo off
chcp 65001 >nul
rem Обёртка над Serena.DotNet (Tools\serena-dotnet\upstream).
rem Сборку, свежесть и сборку зависимостей делает Tools\tool-run: своих проверок наличия exe здесь нет.
rem Команды: build ^| test ^| version ^| serve ^| selftest ^| update-upstream -Ref <ref> (см. README.md)
setlocal
rem Comate подставляет PLATFORM=saas - без снятия сборка падает (MSB4126).
set "PLATFORM="
for %%I in ("%~dp0..\..") do set "ROOT=%%~fI"
set "CLI=%ROOT%\Tools\serena-dotnet\upstream\src\Serena.Cli\Serena.Cli.csproj"
set "TOOLRUN=%ROOT%\Tools\tool-run\run.cmd"

if "%~1"=="" goto help
if /I "%~1"=="build" goto build
if /I "%~1"=="test" goto test
if /I "%~1"=="version" goto version
if /I "%~1"=="serve" goto serve
if /I "%~1"=="update-upstream" goto update-upstream
if /I "%~1"=="selftest" goto selftest
goto help

:build
call "%TOOLRUN%" "%CLI%" --build & call exit /b %%ERRORLEVEL%%

:test
rem Тесты гоняет dotnet test: MSBuild сам решает, что пересобирать.
dotnet test "%ROOT%\Tools\serena-dotnet\upstream\Serena.slnx" -c Release -p:Platform="Any CPU" & call exit /b %%ERRORLEVEL%%

:version
call "%TOOLRUN%" "%CLI%" -- --version & call exit /b %%ERRORLEVEL%%

:serve
call "%TOOLRUN%" "%CLI%" -- serve %2 %3 %4 %5 %6 & call exit /b %%ERRORLEVEL%%

:selftest
rem Тест — TUnit-проект; фикстура и сценарий зашиты в тест.
call "%ROOT%\Tools\serena-dotnet\SerenaDotnet.Tests\run.cmd" --treenode-filter "/*/*/CloneSelftestTests/*" & call exit /b %%ERRORLEVEL%%

:update-upstream
rem Ручное обновление вендоренного upstream (Tools\serena-dotnet\UpdateUpstream, см. README.md).
call "%~dp0UpdateUpstream\run.cmd" %2 %3 %4 %5 & call exit /b %%ERRORLEVEL%%

:help
echo usage: run.cmd build^|test^|version^|serve [--project DIR]^|selftest^|update-upstream -Ref ^<ref^>

:end
endlocal
