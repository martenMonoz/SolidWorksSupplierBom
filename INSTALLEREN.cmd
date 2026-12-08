@echo off
set "SupplierBomSelf=%~f0"
set "SupplierBomArgs=%*"
set "TITLE=Stuklijst per leverancier - installeren"
setlocal DisableDelayedExpansion
title %TITLE%
rem Vraag zelf om beheerdersrechten (UAC), zodat je niets met PowerShell hoeft te doen.
net session >nul 2>&1
if errorlevel 1 (
    echo Beheerdersrechten aanvragen...
    if "%~1"=="" (
        powershell -NoProfile -Command "Start-Process -FilePath $env:SupplierBomSelf -Verb RunAs"
    ) else (
        powershell -NoProfile -Command "Start-Process -FilePath $env:SupplierBomSelf -ArgumentList $env:SupplierBomArgs -Verb RunAs"
    )
    exit /b
)
cd /d "%~dp0"
set "PS=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
if exist "%SystemRoot%\Sysnative\WindowsPowerShell\v1.0\powershell.exe" set "PS=%SystemRoot%\Sysnative\WindowsPowerShell\v1.0\powershell.exe"
if not exist "%~dp0Install.ps1" (
    echo FOUT: dit bestand staat niet in de uitgepakte map.
    echo Pak de ZIP eerst uit: rechtermuisknop op de ZIP, Alles uitpakken.
    goto :End
)

:CheckSolidWorks
tasklist /FI "IMAGENAME eq SLDWORKS.exe" 2>nul | find /I "SLDWORKS.exe" >nul
if not errorlevel 1 (
    echo.
    echo SOLIDWORKS is nog geopend. Sla je werk op en sluit SOLIDWORKS.
    echo Druk daarna op een toets om verder te gaan.
    pause >nul
    goto :CheckSolidWorks
)

echo ============================================================
echo  Stuklijst per leverancier voor SOLIDWORKS 2024 - installeren
echo ============================================================
echo.

rem Kant-en-klaar pakket: de plugin is al gebouwd, dus direct installeren.
if exist "%~dp0plugin\SupplierBom.dll" goto :Install
if not exist "%~dp0src\SupplierBom\SupplierBom.csproj" (
    echo FOUT: de map plugin en de broncode ontbreken. Pak de volledige ZIP uit.
    goto :End
)

rem Stap 1: MSBuild zoeken, en zo nodig de gratis Build Tools installeren.
call :FindMSBuild
if not defined SupplierBomMSBuild (
    echo De Microsoft Build Tools ontbreken. Die zijn nodig om de plugin te bouwen.
    where winget >nul 2>&1
    if errorlevel 1 (
        echo Installeer "Build Tools for Visual Studio 2022" met ".NET desktop build tools"
        echo via https://visualstudio.microsoft.com/downloads/ en start dit bestand opnieuw.
        goto :End
    )
    choice /C JN /M "Nu automatisch installeren (ca. 2 GB, 5-15 minuten)"
    if errorlevel 2 goto :End
    winget install --id Microsoft.VisualStudio.2022.BuildTools -e --accept-package-agreements --accept-source-agreements --override "--quiet --wait --norestart --add Microsoft.VisualStudio.Workload.ManagedDesktopBuildTools --add Microsoft.Net.Component.4.8.TargetingPack --includeRecommended"
    call :FindMSBuild
    if not defined SupplierBomMSBuild (
        echo FOUT: de Build Tools zijn niet gevonden na de installatie. Herstart de pc en probeer opnieuw.
        goto :End
    )
)

rem Stap 2: bouwen en testen.
echo.
echo Bouwen en testen...
set "SupplierBomNoPause=1"
call "%~dp0START-BUILD.cmd" %1
if errorlevel 1 goto :End

rem Stap 3: installeren en registreren.
:Install
echo.
echo Installeren...
"%PS%" -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install.ps1"
if errorlevel 1 (
    echo FOUT: de installatie is mislukt. Zie de melding hierboven.
    goto :End
)
echo.
echo ============================================================
echo  Klaar. Start SOLIDWORKS 2024: de plugin laadt automatisch.
echo  Je vindt hem rechts in de Task Pane en onder Tools.
echo ============================================================
goto :End

:FindMSBuild
set "SupplierBomMSBuild="
set "SupplierBomVsWhere=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if exist "%SupplierBomVsWhere%" for /f "usebackq delims=" %%M in (`"%SupplierBomVsWhere%" -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\Current\Bin\MSBuild.exe`) do if not defined SupplierBomMSBuild set "SupplierBomMSBuild=%%M"
if not defined SupplierBomMSBuild for /f "delims=" %%M in ('where MSBuild.exe 2^>nul') do if not defined SupplierBomMSBuild set "SupplierBomMSBuild=%%M"
exit /b 0

:End
echo.
echo Druk op een toets om dit venster te sluiten.
pause >nul
exit /b
