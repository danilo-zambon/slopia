@echo off
setlocal
chcp 65001 >nul
title Slopia - Client
cd /d "%~dp0"

echo ==================================================
echo   SLOPIA - ABRINDO CLIENT (Caves of Qud / 4K)
echo ==================================================
echo   Dica: Pressione [F11] no jogo para Tela Cheia.
echo.

set ALREADY_RUNNING=0
tasklist /FI "IMAGENAME eq Slopia.Client.exe" 2>nul | find /I "Slopia.Client.exe" >nul
if "%ERRORLEVEL%"=="0" set ALREADY_RUNNING=1

if "%ALREADY_RUNNING%"=="1" (
    if exist "src\Slopia.Client\bin\Debug\net10.0\Slopia.Client.exe" (
        echo Outro client ja esta aberto - iniciando nova instancia sem recompilar...
        dotnet run --no-build --project src\Slopia.Client -- %*
    ) else (
        dotnet run --project src\Slopia.Client -- %*
    )
) else (
    dotnet run --project src\Slopia.Client -- %*
)

set EXIT_CODE=%ERRORLEVEL%
if not "%EXIT_CODE%"=="0" (
    echo.
    echo [ERRO] O client encerrou com codigo %EXIT_CODE%.
    pause
)

endlocal
exit /b %EXIT_CODE%
