[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'tools\Find-MSBuild.ps1')
$msbuild = Find-MSBuild
& $msbuild (Join-Path $PSScriptRoot 'tests\SupplierBom.Core.Tests.csproj') /t:Build /nologo /p:Configuration=Release
if ($LASTEXITCODE -ne 0) { throw "Testbuild mislukt (exitcode $LASTEXITCODE)." }
& (Join-Path $PSScriptRoot 'tests\bin\Release\SupplierBom.Core.Tests.exe')
if ($LASTEXITCODE -ne 0) { throw "Tests mislukt (exitcode $LASTEXITCODE)." }
