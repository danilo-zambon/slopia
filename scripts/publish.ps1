<#
.SYNOPSIS
    Empacota Slopia.Server e Slopia.Client em binários self-contained para Windows (win-x64) e Linux (linux-x64).
.EXAMPLE
    .\scripts\publish.ps1
    .\scripts\publish.ps1 -Runtimes @("win-x64")
#>
param(
    [string[]]$Runtimes = @("win-x64", "linux-x64"),
    [string]$Configuration = "Release",
    [switch]$FrameworkDependent
)

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$PublishRoot = Join-Path $RepoRoot "publish"
$SelfContained = if ($FrameworkDependent) { "false" } else { "true" }

Write-Host "=== Slopia Cross-Platform Packager ($Configuration | self-contained=$SelfContained) ===" -ForegroundColor Cyan

foreach ($rid in $Runtimes) {
    $serverOut = Join-Path $PublishRoot "$rid\slopia-server"
    $clientOut = Join-Path $PublishRoot "$rid\slopia-client"

    Write-Host "`n[1/2] Publicando Slopia.Server ($rid) -> $serverOut" -ForegroundColor Yellow
    dotnet publish (Join-Path $RepoRoot "src\Slopia.Server\Slopia.Server.csproj") `
        -c $Configuration -r $rid --self-contained $SelfContained `
        -p:PublishSingleFile=false -o $serverOut
    if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar Slopia.Server para $rid" }

    Write-Host "[2/2] Publicando Slopia.Client ($rid) -> $clientOut" -ForegroundColor Yellow
    dotnet publish (Join-Path $RepoRoot "src\Slopia.Client\Slopia.Client.csproj") `
        -c $Configuration -r $rid --self-contained $SelfContained `
        -p:PublishSingleFile=false -o $clientOut
    if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar Slopia.Client para $rid" }
}

Write-Host "`nEmpacotamento concluído com sucesso em: $PublishRoot" -ForegroundColor Green
