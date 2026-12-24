@echo off
setlocal
if "%~1"=="" (
  echo Drag your own installed game directory onto this file. Read TESTER-START.md first.
  pause
  exit /b 2
)
if not exist "%~f1\Hearthstone.exe" (
  echo Select the directory containing Hearthstone.exe.
  pause
  exit /b 2
)
start "" /wait "%~dp0app\SoloStone.exe" setup --modded --source "%~f1"
if errorlevel 1 (
  echo Setup stopped. Your original client and saves are kept.
  pause
  exit /b 1
)
echo Ready. Use 11-Play-Solo.cmd to launch the separate game copy.
pause
