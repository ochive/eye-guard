@echo off
taskkill /IM EyeNurse.exe /F >nul 2>&1
start /wait "" "%~dp0EyeNurse.exe" --autostart-disable
