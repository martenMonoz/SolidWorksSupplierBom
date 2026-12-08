@echo off
set "SupplierBomSelf=%~f0"
set "SupplierBomArgs=%*"
set "TITLE=Stuklijst per leverancier - verwijderen"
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

choice /C JN /M "Stuklijst per leverancier uit SOLIDWORKS verwijderen"
if errorlevel 2 goto :End
"%PS%" -NoProfile -ExecutionPolicy Bypass -File "%~dp0Uninstall.ps1"
:End
echo.
echo Druk op een toets om dit venster te sluiten.
pause >nul
exit /b
