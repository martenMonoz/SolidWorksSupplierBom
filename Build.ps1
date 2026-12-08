[CmdletBinding()]
param(
    [string]$SolidWorksInteropDir = 'C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS\api\redist',
    [ValidateSet('Release', 'Debug')][string]$Configuration = 'Release'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'tools\Assert-SolidWorks2024.ps1')
foreach ($name in @('SolidWorks.Interop.sldworks.dll', 'SolidWorks.Interop.swconst.dll', 'SolidWorks.Interop.swpublished.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $SolidWorksInteropDir $name))) {
        throw "API-bestand ontbreekt: $name. Geef de juiste map op met -SolidWorksInteropDir."
    }
}
Assert-SolidWorks2024Interop -Directory $SolidWorksInteropDir
. (Join-Path $PSScriptRoot 'tools\Find-MSBuild.ps1')
$msbuild = Find-MSBuild
$project = Join-Path $PSScriptRoot 'src\SupplierBom\SupplierBom.csproj'
$interop = (Resolve-Path -LiteralPath $SolidWorksInteropDir).Path
Write-Host 'Bouwen voor SOLIDWORKS 2024, Windows x64, .NET Framework 4.8.'
& $msbuild $project /t:Build /m /nologo "/p:Configuration=$Configuration" /p:Platform=x64 "/p:SolidWorksInteropDir=$interop"
if ($LASTEXITCODE -ne 0) { throw "Build mislukt (exitcode $LASTEXITCODE)." }
Write-Host "Gebouwd: $(Join-Path $PSScriptRoot "src\SupplierBom\bin\$Configuration\SupplierBom.dll")"
