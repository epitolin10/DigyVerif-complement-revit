@echo off
rem Construit le complément pour chaque Revit installé (2025 et suivants). Demande le SDK .NET.
setlocal enabledelayedexpansion
chcp 65001 >nul
cd /d "%~dp0"
set DOTNET_CLI_TELEMETRY_OPTOUT=1
where dotnet >nul 2>nul || (echo Le SDK .NET manque : https://dotnet.microsoft.com/download & exit /b 1)

set FAIT=0
for /l %%v in (2025,1,2035) do if exist "%ProgramW6432%\Autodesk\Revit %%v\RevitAPI.dll" (
  echo Revit %%v
  dotnet build DigyVerif.Revit -c Release -v q --nologo -p:RevitVersion=%%v || exit /b 1
  set FAIT=1
)
if !FAIT!==0 (echo Aucun Revit 2025 ou plus récent n'est installé sur ce poste. & exit /b 1)
echo.
echo Terminé. Fermez Revit, puis lancez installer.cmd
