@echo off
rem Build the portable zip for McpPilotUI, same contents as the Release workflow:
rem McpPilotUI.exe + README.md + LICENSE + CHANGELOG.md. Never data/, settings.json,
rem bin/, obj/, or credentials.
setlocal
cd /d "%~dp0"

rem Read the version from McpPilotUI.csproj (<Version>x.y.z</Version>)
for /f "tokens=3 delims=<>" %%V in ('findstr /c:"<Version>" McpPilotUI.csproj') do set "VERSION=%%V"
if "%VERSION%"=="" (
  echo ERROR: could not read <Version> from McpPilotUI.csproj.
  pause
  endlocal
  exit /b 1
)

rem Publish first, so the zip always contains the current exe
rem (same publish as build.bat, without its pause)
where dotnet >nul 2>&1
if errorlevel 1 (
  echo ERROR: dotnet SDK not found in PATH.
  echo Install .NET 10 SDK from https://dotnet.microsoft.com/download
  pause
  endlocal
  exit /b 1
)
dotnet build McpPilotUI.csproj -c Release --nologo
if errorlevel 1 goto :failed
if exist "%~dp0dist" rmdir /s /q "%~dp0dist"
dotnet publish McpPilotUI.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "%~dp0dist" --nologo
if errorlevel 1 goto :failed
del /q "%~dp0dist\*.pdb" 2>nul

set "ZIP=McpPilotUI-%VERSION%-windows-x64-portable.zip"
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$ErrorActionPreference='Stop';" ^
  "New-Item -ItemType Directory -Force -Path portable | Out-Null;" ^
  "Copy-Item dist\McpPilotUI.exe, README.md, LICENSE, CHANGELOG.md portable\;" ^
  "Compress-Archive -Path portable\* -DestinationPath \"dist\%ZIP%\" -Force;" ^
  "Remove-Item -Recurse -Force portable;" ^
  "Get-ChildItem dist | Format-Table Name, Length"
if errorlevel 1 (
  echo ERROR: zip creation failed.
  pause
  endlocal
  exit /b 1
)

echo.
echo Done. Zip: %~dp0dist\%ZIP%
pause
endlocal
exit /b 0

:failed
echo Build failed, zip not created.
pause
endlocal
exit /b 1
