@echo off
rem Switch NetSpeed back to embedded (inside the taskbar) mode.
echo float=0> "%APPDATA%\netspeed.txt"
taskkill /f /im NetSpeed.exe >nul 2>&1
start "" "%~dp0NetSpeed.exe"
echo Embedded mode enabled.
