@echo off
setlocal
set DOTNET_CLI_HOME=%~dp0.dotnet-home
set NUGET_PACKAGES=%~dp0.nuget-cache
if "%SLOPIA_STUDIO_URL%"=="" set SLOPIA_STUDIO_URL=http://127.0.0.1:5088
if "%SLOPIA_STUDIO_ADMIN_USER%"=="" set SLOPIA_STUDIO_ADMIN_USER=danilo
if "%SLOPIA_STUDIO_ADMIN_PASS%"=="" set SLOPIA_STUDIO_ADMIN_PASS=1234
echo Iniciando Slopia Approval Studio (Privado) em %SLOPIA_STUDIO_URL% ...
dotnet run --project "%~dp0tools\ApprovalStudio.Web\ApprovalStudio.Web.csproj" -c Release --no-restore
endlocal
