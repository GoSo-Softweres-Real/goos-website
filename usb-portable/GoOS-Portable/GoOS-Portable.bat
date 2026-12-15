@echo off
setlocal
set "ROOT=%~dp0"
set "PY="

where py >nul 2>nul && set "PY=py -3"
if not defined PY where python >nul 2>nul && set "PY=python"
if not defined PY where python3 >nul 2>nul && set "PY=python3"

if not defined PY (
  echo [GoOS Portable] Python 3.10+ was not found.
  echo Install Python from https://www.python.org/downloads/ and try again.
  echo.
  echo You can still browse this portable GoOS folder manually.
  start "" "%ROOT%"
  pause
  exit /b 1
)

%PY% "%ROOT%goos\launcher.py" %*
if errorlevel 1 (
  echo.
  echo [GoOS Portable] Launcher exited with an error.
  pause
)
