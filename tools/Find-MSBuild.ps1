function Find-MSBuild {
    $found = Get-Command 'MSBuild.exe' -ErrorAction SilentlyContinue
    if ($found) { return $found.Source }
    $programs = [Environment]::GetEnvironmentVariable('ProgramFiles(x86)')
    $vswhere = Join-Path $programs 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path -LiteralPath $vswhere) {
        $candidates = @(& $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\MSBuild.exe')
        if ($candidates.Count -gt 0 -and (Test-Path -LiteralPath $candidates[0])) {
            return $candidates[0]
        }
    }
    throw 'MSBuild ontbreekt. Installeer Visual Studio 2022 of Build Tools met .NET desktop build tools en de .NET Framework 4.8 targeting pack.'
}
