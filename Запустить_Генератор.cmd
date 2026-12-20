@echo off
setlocal
set "DIR=%~dp0"
set "EXE=%DIR%NcStudio_Probe_Generator.exe"
set "HTA=%DIR%NcStudio_Probe_Generator.hta"
if exist "%EXE%" (
    start "" "%EXE%"
    if not errorlevel 1 exit /b 0
)
if exist "%HTA%" (
    start "" "%SystemRoot%\System32\mshta.exe" "%HTA%"
    exit /b 0
)
exit /b 1
