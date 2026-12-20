@echo off
rem Switch NetSpeed to floating mode (use this if the meter is invisible when embedded).
echo float=1> "%APPDATA%\netspeed.txt"
taskkill /f /im NetSpeed.exe >nul 2>&1
start "" "%~dp0NetSpeed.exe"
echo Floating mode enabled.
