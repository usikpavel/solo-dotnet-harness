@echo off
rem text: one entry point for text tools (see README.md).
rem First argument is the topic; the rest is passed to the tool as is.
setlocal
set "HERE=%~dp0"
set "TOPIC="

if /i "%~1"=="eol" ( set "TARGET=%HERE%..\text-eol\run.cmd" & goto forward )
if /i "%~1"=="bom" ( set "TARGET=%HERE%..\ps-utf8-bom\run.cmd" & goto forward )
if /i "%~1"=="decode" ( set "TARGET=%HERE%..\console-utf8\run.cmd" & set "TOPIC=decode" & goto forward )
if /i "%~1"=="suspect" ( set "TARGET=%HERE%..\console-utf8\run.cmd" & set "TOPIC=suspect" & goto forward )

echo Usage: Tools\text\run.cmd ^<eol^|bom^|decode^|suspect^> [arguments]
echo   eol        - text-eol: line endings
echo   bom        - ps-utf8-bom: UTF-8 with BOM
echo   decode     - console-utf8: re-encode a file
echo   suspect    - console-utf8: find mojibake lines
exit /b 1

:forward
rem %* does not change after shift: collect the rest manually, keeping path quotes.
shift
set "REST="
:collect
if "%~1"=="" goto run
set "REST=%REST% "%~1""
shift
goto collect

:run
call "%TARGET%" %TOPIC% %REST% & call exit /b %%ERRORLEVEL%%
