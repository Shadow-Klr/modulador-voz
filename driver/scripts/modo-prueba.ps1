<#
.SYNOPSIS
  Activa o desactiva el modo prueba (test signing) de Windows, necesario para
  cargar el driver «ModuladorVoz» firmado con un certificado de prueba.

.EXAMPLE
  .\modo-prueba.ps1 -Activar
.EXAMPLE
  .\modo-prueba.ps1 -Desactivar
#>
[CmdletBinding()]
param(
    [switch]$Activar,
    [switch]$Desactivar
)

$ErrorActionPreference = 'Stop'

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Error 'Ejecuta este script en una PowerShell abierta como administrador.'
}

if ($Activar -eq $Desactivar) {
    Write-Host 'Indica -Activar o -Desactivar.'
    exit 1
}

try {
    $secureBoot = Confirm-SecureBootUEFI
} catch {
    $secureBoot = $false
}
if ($Activar -and $secureBoot) {
    Write-Warning 'Secure Boot está activado: Windows no permitirá el modo prueba hasta que lo desactives en la BIOS/UEFI.'
}

$valor = if ($Activar) { 'on' } else { 'off' }
bcdedit /set testsigning $valor | Out-Host
if ($LASTEXITCODE -ne 0) { Write-Error 'bcdedit ha fallado.' }

Write-Host ''
Write-Host "Modo prueba: $valor. Reinicia Windows para aplicar el cambio." -ForegroundColor Green
