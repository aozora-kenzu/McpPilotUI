@echo off
rem Generate McpPilotUI assets: subset IoskeleyMono from D:\Fonts + app icon.
rem Only the 4 font weights the UI needs are bundled (subset Latin).
cd /d "%~dp0.."
python tools\check_env.py
python tools\subset_fonts.py D:\Fonts\IoskeleyMono\IoskeleyMono\Normal\Unhinted
if errorlevel 1 goto :failed
python tools\make_icon.py
if errorlevel 1 goto :failed
echo ASSETS OK
exit /b 0
:failed
echo ASSETS FAILED
exit /b 1
