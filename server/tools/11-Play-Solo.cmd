@echo off
setlocal
start "" /wait "%~dp0app\SoloStone.exe" launch --modded
if errorlevel 1 pause
