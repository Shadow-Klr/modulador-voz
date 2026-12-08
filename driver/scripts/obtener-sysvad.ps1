<#
.SYNOPSIS
  Descarga solo la carpeta audio/sysvad del repositorio oficial
  microsoft/Windows-driver-samples a driver\sysvad-upstream (ignorada por git).
#>
$ErrorActionPreference = 'Stop'
$destino = Join-Path $PSScriptRoot '..\sysvad-upstream'

if (Test-Path $destino) {
    Write-Host "Ya existe $destino. Bórralo si quieres descargarlo de nuevo."
    exit 0
}

git clone --depth 1 --filter=blob:none --sparse https://github.com/microsoft/Windows-driver-samples.git $destino
Push-Location $destino
try {
    git sparse-checkout set audio/sysvad
} finally {
    Pop-Location
}
Write-Host "SysVAD descargado en $destino\audio\sysvad" -ForegroundColor Green
