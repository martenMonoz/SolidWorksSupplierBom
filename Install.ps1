#Requires -RunAsAdministrator
[CmdletBinding()]
param(
    [ValidateSet('Release', 'Debug')][string]$Configuration = 'Release',
    [string]$SourceDir = ''
)
$ErrorActionPreference = 'Stop'
if ([IntPtr]::Size -ne 8) { throw 'Open de 64-bits Windows PowerShell als administrator.' }
if (Get-Process -Name SLDWORKS -ErrorAction SilentlyContinue) { throw 'Sluit SOLIDWORKS voordat je de add-in installeert.' }
# Kant-en-klaar pakket: map "plugin". Anders: eigen build in src\SupplierBom\bin.
$source = $SourceDir
if (-not $source) {
    $prebuilt = Join-Path $PSScriptRoot 'plugin'
    if (Test-Path -LiteralPath (Join-Path $prebuilt 'SupplierBom.dll')) { $source = $prebuilt }
    else { $source = Join-Path $PSScriptRoot "src\SupplierBom\bin\$Configuration" }
}
$files = @('SupplierBom.dll', 'SolidWorks.Interop.sldworks.dll', 'SolidWorks.Interop.swconst.dll', 'SolidWorks.Interop.swpublished.dll')
foreach ($name in $files) {
    if (-not (Test-Path -LiteralPath (Join-Path $source $name))) { throw "Bouw het project eerst. Bestand ontbreekt: $name" }
}
. (Join-Path $PSScriptRoot 'tools\Assert-SolidWorks2024.ps1')
Assert-SolidWorks2024Interop -Directory $source
$target = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'SolidWorksSupplierBom'
New-Item -ItemType Directory -Path $target -Force | Out-Null
foreach ($name in $files) {
    Copy-Item -LiteralPath (Join-Path $source $name) -Destination (Join-Path $target $name) -Force
}
$regasm = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe'
if (-not (Test-Path -LiteralPath $regasm)) { throw '.NET Framework 4.x RegAsm ontbreekt.' }
& $regasm (Join-Path $target 'SupplierBom.dll') /codebase /nologo
if ($LASTEXITCODE -ne 0) { throw "COM-registratie mislukt (exitcode $LASTEXITCODE)." }
# Plugin automatisch laden bij het opstarten van SOLIDWORKS (per gebruiker).
try {
    $startup = 'HKCU:\Software\SolidWorks\AddInsStartup\{9772AB80-2B94-4A78-A5CD-C70C6D831F9E}'
    New-Item -Path $startup -Force | Out-Null
    Set-ItemProperty -Path $startup -Name '(default)' -Value 1 -Type DWord
    Write-Host 'Geïnstalleerd voor SOLIDWORKS 2024. De plugin laadt automatisch bij het starten van SOLIDWORKS.'
} catch {
    Write-Host 'Geïnstalleerd voor SOLIDWORKS 2024. Activeer Stuklijst per leverancier via Tools > Add-Ins.'
}
