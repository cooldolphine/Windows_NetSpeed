@echo off
cd /d "%~dp0"
taskkill /f /im NetSpeed.exe >nul 2>&1
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /optimize+ /target:winexe /out:NetSpeed.exe /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll NetSpeed.cs
if errorlevel 1 (
  echo Build failed.
  pause
  exit /b 1
)

rem --- Start automatically at login via the Startup folder ---
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v NetSpeed /f >nul 2>&1
powershell -NoProfile -ExecutionPolicy Bypass -Command "$s=(New-Object -ComObject WScript.Shell).CreateShortcut([Environment]::GetFolderPath('Startup')+'\NetSpeed.lnk'); $s.TargetPath='%~dp0NetSpeed.exe'; $s.WorkingDirectory='%~dp0'; $s.Save()"
if exist "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\NetSpeed.lnk" (
  echo Startup shortcut created.
) else (
  echo Could not create the startup shortcut.
)

echo Built NetSpeed.exe - starting it now.
start "" NetSpeed.exe
