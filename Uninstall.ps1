#Requires -RunAsAdministrator
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
if ([IntPtr]::Size -ne 8) { throw 'Open de 64-bits Windows PowerShell als administrator.' }
if (Get-Process -Name SLDWORKS -ErrorAction SilentlyContinue) { throw 'Sluit SOLIDWORKS voordat je de add-in verwijdert.' }
$target = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'SolidWorksSupplierBom'
$dll = Join-Path $target 'SupplierBom.dll'
if (-not (Test-Path -LiteralPath $dll)) { throw 'De geïnstalleerde add-in is niet gevonden.' }
$regasm = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe'
& $regasm $dll /unregister /nologo
if ($LASTEXITCODE -ne 0) { throw "COM-deregistratie mislukt (exitcode $LASTEXITCODE)." }
foreach ($name in @('SupplierBom.dll', 'SolidWorks.Interop.sldworks.dll', 'SolidWorks.Interop.swconst.dll', 'SolidWorks.Interop.swpublished.dll')) {
    $path = Join-Path $target $name
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
}
if (@(Get-ChildItem -LiteralPath $target -Force).Count -eq 0) { Remove-Item -LiteralPath $target }
Write-Host 'De add-in is verwijderd. Persoonlijke instellingen en de lokale Google-aanmelding blijven bewaard.'
