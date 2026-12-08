@echo off
setlocal DisableDelayedExpansion
set "SupplierBomRoot=%~dp0"
set "SupplierBomProject=%~dp0src\SupplierBom\SupplierBom.csproj"
set "SupplierBomBuildLog=%~dp0build-log.txt"
set "SupplierBomInteropDir=C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS\api\redist"
if not "%~1"=="" set "SupplierBomInteropDir=%~1"
echo SOLIDWORKS 2024 - stuklijst per leverancier
echo.
echo De build en controles worden uitgevoerd. Even wachten...
echo De volledige uitvoer wordt bewaard in:
echo "%SupplierBomBuildLog%"
echo.
call :Build >"%SupplierBomBuildLog%" 2>&1
set "SupplierBomBuildExitCode=%errorlevel%"
type "%SupplierBomBuildLog%"
echo.
if "%SupplierBomBuildExitCode%"=="0" (
    echo Build en controles voltooid.
    echo De DLL staat in src\SupplierBom\bin\Release.
) else (
    echo De build of een controle is mislukt. Exitcode: %SupplierBomBuildExitCode%.
    echo Stuur het bestand build-log.txt uit deze map.
)
echo.
if defined SupplierBomNoPause exit /b %SupplierBomBuildExitCode%
echo Druk op een toets om dit venster te sluiten.
pause >nul
exit /b %SupplierBomBuildExitCode%

:Build
echo Starter: rechtstreeks MSBuild
echo Project: "%SupplierBomProject%"
echo API-map: "%SupplierBomInteropDir%"
echo.
if not exist "%SupplierBomProject%" (
    echo FOUT: het projectbestand ontbreekt. Pak de volledige ZIP uit.
    exit /b 1
)
for %%F in (SolidWorks.Interop.sldworks.dll SolidWorks.Interop.swconst.dll SolidWorks.Interop.swpublished.dll) do if not exist "%SupplierBomInteropDir%\%%F" (
    echo FOUT: "%SupplierBomInteropDir%\%%F" ontbreekt.
    echo Start vanuit een opdrachtprompt met de juiste API-map:
    echo START-BUILD.cmd "D:\SOLIDWORKS 2024\api\redist"
    exit /b 1
)
set "SupplierBomMSBuild="
set "SupplierBomVsWhere=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if exist "%SupplierBomVsWhere%" for /f "usebackq delims=" %%M in (`"%SupplierBomVsWhere%" -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\Current\Bin\MSBuild.exe`) do if not defined SupplierBomMSBuild set "SupplierBomMSBuild=%%M"
if not defined SupplierBomMSBuild for /f "delims=" %%M in ('where MSBuild.exe 2^>nul') do if not defined SupplierBomMSBuild set "SupplierBomMSBuild=%%M"
if not defined SupplierBomMSBuild if exist "%ProgramFiles(x86)%\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe" set "SupplierBomMSBuild=%ProgramFiles(x86)%\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
if not defined SupplierBomMSBuild (
    echo FOUT: MSBuild ontbreekt. Installeer Visual Studio 2022 Build Tools met .NET desktop-buildtools.
    exit /b 1
)
if not exist "%SupplierBomMSBuild%" (
    echo FOUT: de gevonden MSBuild bestaat niet: "%SupplierBomMSBuild%"
    exit /b 1
)
echo MSBuild: "%SupplierBomMSBuild%"
echo.
echo Stap 1 van 3: plugin bouwen
"%SupplierBomMSBuild%" "%SupplierBomProject%" /t:Build /m /nologo /p:Configuration=Release /p:Platform=x64 "/p:SolidWorksInteropDir=%SupplierBomInteropDir%"
if errorlevel 1 exit /b 1
echo.
echo Stap 2 van 3: regressietests bouwen
"%SupplierBomMSBuild%" "%SupplierBomRoot%tests\SupplierBom.Core.Tests.csproj" /t:Build /nologo /p:Configuration=Release
if errorlevel 1 exit /b 1
echo.
echo Stap 3 van 3: regressietests uitvoeren
"%SupplierBomRoot%tests\bin\Release\SupplierBom.Core.Tests.exe"
if errorlevel 1 exit /b 1
exit /b 0
