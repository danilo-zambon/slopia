<#
.SYNOPSIS
    Empacota Slopia.Server e Slopia.Client em binários self-contained organizados (apenas o executável na raiz e todos os demais arquivos em 'arquivos/').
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

function Organize-PublishedFolder {
    param([string]$Folder, [string]$ExeName)
    $arquivosDir = Join-Path $Folder "arquivos"
    New-Item -ItemType Directory -Force -Path $arquivosDir | Out-Null

    Get-ChildItem -Path $Folder -Force | ForEach-Object {
        if ($_.Name -eq $ExeName -or $_.Name -eq "arquivos") {
            return
        }
        $dest = Join-Path $arquivosDir $_.Name
        if (Test-Path $dest) {
            Remove-Item -Path $dest -Recurse -Force
        }
        Move-Item -Path $_.FullName -Destination $dest -Force
    }
}

Write-Host "=== Slopia Cross-Platform Packager ($Configuration | self-contained=$SelfContained | single-file=true) ===" -ForegroundColor Cyan

foreach ($rid in $Runtimes) {
    $serverOut = Join-Path $PublishRoot "$rid\slopia-server"
    $clientOut = Join-Path $PublishRoot "$rid\slopia-client"
    $ext = if ($rid.StartsWith("win")) { ".exe" } else { "" }

    if (Test-Path $serverOut) { Remove-Item $serverOut -Recurse -Force }
    if (Test-Path $clientOut) { Remove-Item $clientOut -Recurse -Force }

    Write-Host "`n[1/2] Publicando Slopia.Server ($rid) -> $serverOut" -ForegroundColor Yellow
    dotnet publish (Join-Path $RepoRoot "src\Slopia.Server\Slopia.Server.csproj") `
        -c $Configuration -r $rid --self-contained $SelfContained `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
        -p:DebugType=None -p:DebugSymbols=false -o $serverOut
    if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar Slopia.Server para $rid" }
    Organize-PublishedFolder -Folder $serverOut -ExeName "Slopia.Server$ext"

    Write-Host "[2/2] Publicando Slopia.Client ($rid) -> $clientOut" -ForegroundColor Yellow
    dotnet publish (Join-Path $RepoRoot "src\Slopia.Client\Slopia.Client.csproj") `
        -c $Configuration -r $rid --self-contained $SelfContained `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
        -p:DebugType=None -p:DebugSymbols=false -o $clientOut
    if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar Slopia.Client para $rid" }
    Organize-PublishedFolder -Folder $clientOut -ExeName "Slopia.Client$ext"
}

Write-Host "`nEmpacotamento concluido com sucesso (apenas executavel na raiz + pasta 'arquivos/') em: $PublishRoot" -ForegroundColor Green
