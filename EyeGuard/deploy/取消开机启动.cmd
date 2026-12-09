@echo off
taskkill /IM EyeGuard.exe /F >nul 2>&1
start /wait "" "%~dp0EyeGuard.exe" --autostart-disable
