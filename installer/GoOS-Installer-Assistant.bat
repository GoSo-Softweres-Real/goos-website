@echo off
setlocal
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0GoOS-Installer-Assistant.ps1" %*
