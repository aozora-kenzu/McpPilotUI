@echo off
rem Build McpPilotUI dan tulis hasilnya ke build.log (dipakai saat build
rem dijalankan di background supaya tidak kena timeout tunnel).
cd /d "%~dp0"
dotnet build McpPilotUI.csproj -c Release --nologo > build.log 2>&1
echo EXIT:%ERRORLEVEL% >> build.log
