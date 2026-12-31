@echo off
rem Installe le complément pour la personne connectée à Windows. Aucun droit d'administration nécessaire.
rem   installer.cmd            installe
rem   installer.cmd /retirer   retire le complément et ses réglages, jeton compris
setlocal enabledelayedexpansion
chcp 65001 >nul
cd /d "%~dp0"
set CIBLE=%APPDATA%\Autodesk\Revit\Addins

tasklist /fi "imagename eq Revit.exe" 2>nul | find /i "Revit.exe" >nul && (echo Fermez Revit, puis recommencez. & goto erreur)

if /i "%~1"=="/retirer" (
  for /d %%d in ("%CIBLE%\*") do (
    if exist "%%d\DigyVerif.addin" del "%%d\DigyVerif.addin"
    if exist "%%d\DigyVerif\DigyVerif.Revit.dll" del "%%d\DigyVerif\DigyVerif.Revit.dll"
    if exist "%%d\DigyVerif" rmdir "%%d\DigyVerif"
  )
  if exist "%APPDATA%\DigyVerif\revit.json" del "%APPDATA%\DigyVerif\revit.json"
  if exist "%APPDATA%\DigyVerif" rmdir "%APPDATA%\DigyVerif"
  echo Le complément est retiré. Supprimez aussi son jeton dans DigyVerif, écran « Mon compte ».
  goto fin
)

if not exist installation (echo Le complément n'est pas encore construit : lancez construire.cmd & goto erreur)
set FAIT=0
for /d %%d in (installation\*) do if exist "%ProgramW6432%\Autodesk\Revit %%~nxd\RevitAPI.dll" (
  if not exist "%CIBLE%\%%~nxd\DigyVerif" mkdir "%CIBLE%\%%~nxd\DigyVerif" || goto erreur
  copy /y "%%d\DigyVerif.Revit.dll" "%CIBLE%\%%~nxd\DigyVerif\" >nul || goto erreur
  copy /y "%%d\DigyVerif.addin" "%CIBLE%\%%~nxd\" >nul || goto erreur
  echo Installé pour Revit %%~nxd
  set FAIT=1
)
if !FAIT!==0 (echo Aucune version de Revit prévue par ce complément n'est installée sur ce poste. & goto erreur)
echo.
echo Ouvrez Revit : le bouton « Envoyer vers DigyVerif » est dans l'onglet Compléments.

:fin
if not defined SANS_PAUSE pause
exit /b 0

:erreur
if not defined SANS_PAUSE pause
exit /b 1
