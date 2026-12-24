@echo off
setlocal
start "" /wait "%~dp0app\SoloStone.exe" launch --modded --unlocked
if errorlevel 1 pause
