@echo off
rem Publish McpPilotUI sebagai portable single-file dan tulis hasilnya ke publish.log.
cd /d "%~dp0"
if exist "%~dp0dist" rmdir /s /q "%~dp0dist"
dotnet publish McpPilotUI.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "%~dp0dist" --nologo > publish.log 2>&1
echo EXIT:%ERRORLEVEL% >> publish.log
del /q "%~dp0dist\*.pdb" 2>nul
dir "%~dp0dist\McpPilotUI.exe" >> publish.log 2>&1
