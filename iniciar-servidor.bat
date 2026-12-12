@echo off
setlocal
chcp 65001 >nul
title Slopia - Servidor Dedicado (20 Hz)
cd /d "%~dp0"

echo ==================================================
echo   SLOPIA - SERVIDOR DEDICADO AUTORITATIVO (20 Hz)
echo ==================================================
echo.
echo   WebSocket : ws://127.0.0.1:5050/ws
echo   Health    : http://127.0.0.1:5050/health
echo   Encerrar  : Pressione Ctrl+C
echo.

dotnet run --project src\Slopia.Server -- %*
set EXIT_CODE=%ERRORLEVEL%

if not "%EXIT_CODE%"=="0" (
    echo.
    echo [ERRO] O servidor encerrou com codigo %EXIT_CODE%.
    pause
)

endlocal
exit /b %EXIT_CODE%
