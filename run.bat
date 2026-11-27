@echo off
setlocal
set "SCRIPT_DIR=%~dp0"

where py >nul 2>nul
if not errorlevel 1 (
    py -3 "%SCRIPT_DIR%tools\dev.py" %*
    goto :done
)

where python >nul 2>nul
if not errorlevel 1 (
    python "%SCRIPT_DIR%tools\dev.py" %*
    goto :done
)

where python3 >nul 2>nul
if not errorlevel 1 (
    python3 "%SCRIPT_DIR%tools\dev.py" %*
    goto :done
)

echo [ERROR] Python 3 is required to run tools\dev.py. 1>&2
exit /b 1

:done
exit /b %ERRORLEVEL%
