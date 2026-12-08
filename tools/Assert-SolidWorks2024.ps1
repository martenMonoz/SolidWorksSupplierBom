function Assert-SolidWorks2024Interop {
    param([Parameter(Mandatory = $true)][string]$Directory)
    $dll = Join-Path $Directory 'SolidWorks.Interop.sldworks.dll'
    if (-not (Test-Path -LiteralPath $dll)) {
        throw "De SOLIDWORKS 2024 API ontbreekt: $dll"
    }
    $identity = [System.Reflection.AssemblyName]::GetAssemblyName((Resolve-Path -LiteralPath $dll).Path)
    if ($identity.Name -ne 'SolidWorks.Interop.sldworks' -or $identity.Version.Major -ne 32) {
        throw "Deze build is gericht op SOLIDWORKS 2024 (API 32.x). Gevonden: $($identity.FullName). Kies de api\redist-map van je SOLIDWORKS 2024-installatie met -SolidWorksInteropDir."
    }
    Write-Host "SOLIDWORKS 2024 API gevonden: $($identity.Version)"
}
