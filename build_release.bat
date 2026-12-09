@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"

echo ==================================================
echo   Basmagy Pro - Auto Version Bump ^& Velopack Build
echo ==================================================

REM Close any running instances so Release folder is unlocked
taskkill /f /im "BasmagyPro_Portable.exe" >nul 2>&1
taskkill /f /im "BasmagyPro.Desktop.exe" >nul 2>&1
ping -n 2 127.0.0.1 >nul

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
echo Cleaning previous Release folder...
if exist "Release" rmdir /s /q "Release"
if exist "publish_vp" rmdir /s /q "publish_vp"
mkdir "Release"

where vpk >nul 2>&1
if errorlevel 1 goto :portable_only

echo Publishing Velopack Delta-compatible app directory v%APP_VER%...
dotnet publish src\BasmagyPro.Desktop\BasmagyPro.Desktop.csproj -c Release -r win-x64 --self-contained true -p:DebugType=None -p:DebugSymbols=false -o publish_vp
if errorlevel 1 (
    echo [ERROR] Build / Publish failed!
    pause
    exit /b 1
)

echo Packing Velopack Setup (Unified with GitHub Delta Updates)...
vpk pack --packId BasmagyPro --packVersion "%APP_VER%" --channel win --packDir publish_vp --mainExe BasmagyPro.Desktop.exe --icon src\BasmagyPro.Desktop\Resources\Icons\app_icon.ico --packTitle "Basmagy Pro" --outputDir Release
if errorlevel 1 (
    echo [ERROR] Velopack packaging failed!
    pause
    exit /b 1
)
if exist "Release\BasmagyPro-win-Setup.exe" copy /y "Release\BasmagyPro-win-Setup.exe" "Release\BasmagyPro_Setup.exe" >nul
rmdir /s /q "publish_vp" >nul 2>&1
goto :push_git

:portable_only
echo [INFO] vpk CLI not found locally; building Portable EXE only. GitHub Actions will build Velopack Delta Setup.
dotnet publish src\BasmagyPro.Desktop\BasmagyPro.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o Release
if errorlevel 1 (
    echo [ERROR] Build / Publish failed!
    pause
    exit /b 1
)
if exist "Release\LatoFont" rmdir /s /q "Release\LatoFont"
if exist "Release\BasmagyPro.Desktop.exe" move /y "Release\BasmagyPro.Desktop.exe" "Release\BasmagyPro_Portable.exe" >nul

:push_git
echo.
echo Pushing updated version to GitHub...
git add .
git diff --cached --quiet
if errorlevel 1 (
    git commit -m "Release v%APP_VER%"
)
git push -u origin main
if errorlevel 1 (
    echo [WARNING] GitHub push failed. Check your connection or login and run push_github.bat.
) else (
    echo Pushed v%APP_VER% to GitHub! GitHub Actions is building Velopack Delta Release...
)

echo.
echo ==================================================
echo   SUCCESS! Release v%APP_VER% ready in: %~dp0Release\
echo ==================================================
pause
