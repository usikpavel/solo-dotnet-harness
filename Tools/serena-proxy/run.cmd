@echo off
chcp 65001 >nul
rem serena-proxy: прокси MCP к Serena (см. README.md).
rem Сборку, свежесть и внешние зависимости проверяет Tools\tool-run: правка исходников подхватывается
rem следующим запуском, а клон serena-dotnet объявлен в serena-proxy.csproj как <ToolDependency>.
rem Пока прокси работает, его exe занят и сборка поверх упадёт «файл занят»: тогда сначала остановите
rem прокси, а если нужна только команда запущенного прокси — передайте запускатору --no-build напрямую:
rem Tools\tool-run\run.cmd "Tools\serena-proxy" --no-build -- status
setlocal
rem Comate подставляет PLATFORM=saas - без снятия сборка уходит не туда.
set "PLATFORM="
for %%I in ("%~dp0..\..") do set "ROOT=%%~fI"
rem Без call: аргументы не проходят повторный разбор, % в них сохраняется.
"%ROOT%\Tools\tool-run\run.cmd" "%~dp0." -- %* & call exit /b %%ERRORLEVEL%%
