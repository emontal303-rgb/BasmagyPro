@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"

echo ==================================================
echo   Basmagy Pro - Cloud Release (GitHub Actions)
echo ==================================================
echo.

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0bump_version.ps1"
if errorlevel 1 (
    echo [ERROR] Failed to bump version.
    pause
    exit /b 1
)

set "APP_VER=1.0.0"
powershell -NoProfile -Command "$m = [regex]::Match((Get-Content 'src\BasmagyPro.Desktop\BasmagyPro.Desktop.csproj' -Raw), '<Version>([^<]+)</Version>'); if ($m.Success) { [System.IO.File]::WriteAllText('.app_ver.tmp', $m.Groups[1].Value) }"
if exist ".app_ver.tmp" (
    set /p APP_VER=<.app_ver.tmp
    del /q ".app_ver.tmp" >nul 2>&1
)

echo.
echo [1/2] Committing Release v%APP_VER%...
git add .
git diff --cached --quiet
if errorlevel 1 (
    git commit -m "Release v%APP_VER%"
)

echo.
echo [2/2] Pushing to GitHub (Cloud Build via GitHub Actions)...
git push -u origin main
if errorlevel 1 (
    echo [ERROR] GitHub push failed! Check your connection or login and run push_github.bat.
    pause
    exit /b 1
)

echo.
echo ==================================================
echo   SUCCESS! Pushed v%APP_VER% to GitHub!
echo   GitHub Actions is building the Velopack Delta Release.
echo.
echo   Actions:  https://github.com/emontal303-rgb/BasmagyPro/actions
echo   Releases: https://github.com/emontal303-rgb/BasmagyPro/releases/latest
echo ==================================================
pause
