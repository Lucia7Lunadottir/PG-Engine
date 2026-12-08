@echo off
rem Запустить редактор на Windows. Нужны: Python 3 с PyQt6, .NET 10.
chcp 65001 >nul
cd /d "%~dp0"
python editor\main.py %*
if errorlevel 1 pause
