@echo off
rem sshjobs: global .NET tool SshJobs; this wrapper sets the project paths (see README.md).
rem
rem Foreground only: this process IS the service, a child of the VS Code task/terminal, so the
rem studio kills it when the window closes. Started by .vscode/tasks.json (runOn folderOpen).
rem Port: SSHJOBS_PORT from the task environment, otherwise the tool default 9179.
rem
rem ASCII only: cmd.exe reads .cmd files in the OEM codepage.
setlocal
for %%I in ("%~dp0..\..") do set "ROOT=%%~fI"
set "PORT=9179"
if defined SSHJOBS_PORT set "PORT=%SSHJOBS_PORT%"
if not defined SSHJOBS_PORT set "SSHJOBS_PORT=%PORT%"
rem Project config lives in .sshjobs: harness-update owns Tools/sshjobs and removes extra files there.
if not defined SSHJOBS_CONFIG set "SSHJOBS_CONFIG=%ROOT%\.sshjobs\hosts.json"
if not defined SSHJOBS_MCP_CONFIG set "SSHJOBS_MCP_CONFIG=%ROOT%\.comate\mcp.json"
if not defined SSHJOBS_LOG set "SSHJOBS_LOG=%ROOT%\Temp\sshjobs.log"
where sshjobs >nul 2>nul
if errorlevel 1 (
  echo sshjobs: global tool not found. Install: dotnet tool install -g SshJobs
  exit /b 1
)

rem Open the dashboard once the service answers. Only for the plain service start: with arguments
rem (selftest, exec, --help) this launcher is just a pass-through to the tool.
if "%~1"=="" start "" /b powershell -NoProfile -ExecutionPolicy Bypass -Command "for ($i=0; $i -lt 60; $i++) { try { Invoke-RestMethod 'http://127.0.0.1:%PORT%/health' -TimeoutSec 2 | Out-Null; Start-Process 'http://127.0.0.1:%PORT%/'; break } catch { Start-Sleep -Milliseconds 250 } }"

echo sshjobs: http://127.0.0.1:%PORT%/   (MCP endpoint: http://127.0.0.1:%PORT%/mcp; Ctrl+C to stop)
sshjobs %* & call exit /b %%ERRORLEVEL%%
