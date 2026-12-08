@echo off
chcp 65001 >nul
rem serena-proxy: обёртка над глобальным SerenaMcpProxy (см. README.md).
setlocal
where serena-mcp-proxy >nul 2>nul
if errorlevel 1 (
  echo serena-mcp-proxy is not installed. Run: dotnet tool install -g SerenaMcpProxy --prerelease
  call exit /b 1
)
serena-mcp-proxy %* & call exit /b %%ERRORLEVEL%%
