@echo off
chcp 65001 >nul
setlocal

cd /d "%~dp0"

echo ==================================================
echo   Basmagy Pro - Auto Version Bump ^& Release Build
echo ==================================================

REM Close any running instances so Release folder is unlocked
taskkill /f /im "BasmagyPro_Portable.exe" >nul 2>&1
taskkill /f /im "BasmagyPro.Desktop.exe" >nul 2>&1
ping -n 2 127.0.0.1 >nul

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0bump_version.ps1"
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Failed to bump version.
    pause
    exit /b 1
)

echo.
echo Cleaning previous Release folder...
if exist "Release" rmdir /s /q "Release"
if exist "Release\BasmagyPro_Portable.exe" (
    echo [ERROR] Release\BasmagyPro_Portable.exe is still locked! Please close it and try again.
    pause
    exit /b 1
)

echo Publishing Portable single-file EXE to Release folder...
dotnet publish src\BasmagyPro.Desktop\BasmagyPro.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o Release

if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Build / Publish failed!
    pause
    exit /b 1
)

if exist "Release\LatoFont" rmdir /s /q "Release\LatoFont"
if exist "Release\BasmagyPro.Desktop.exe" move /y "Release\BasmagyPro.Desktop.exe" "Release\BasmagyPro_Portable.exe" >nul
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Failed to rename BasmagyPro.Desktop.exe to BasmagyPro_Portable.exe!
    pause
    exit /b 1
)

echo.
echo Building Setup Installer (Inno Setup)...
set "ISCC="
if exist "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if not defined ISCC (
    for /f "delims=" %%i in ('where iscc 2^>nul') do set "ISCC=%%i"
)

if not defined ISCC (
    echo [WARNING] Inno Setup 6 not found. Portable EXE was built, skipping Setup EXE.
) else (
    "%ISCC%" "installer\BasmagyPro.iss"
    if %ERRORLEVEL% NEQ 0 (
        echo [ERROR] Inno Setup compilation failed!
        pause
        exit /b 1
    )
)

echo.
echo Pushing updated version to GitHub...
for /f "usebackq delims=" %%v in (`powershell -NoProfile -Command "if ((Get-Content 'src\BasmagyPro.Desktop\BasmagyPro.Desktop.csproj' -Raw) -match '<Version>([^<]+)</Version>') { $Matches[1] } else { '1.0.0' }"`) do set "APP_VER=%%v"
git add .
git diff --cached --quiet
if %ERRORLEVEL% NEQ 0 (
    git commit -m "Release v%APP_VER%"
)
git push -u origin main
if %ERRORLEVEL% NEQ 0 (
    echo [WARNING] GitHub push failed. Check your connection or login and run push_github.bat.
) else (
    echo Pushed v%APP_VER% to GitHub! GitHub Actions is building BasmagyPro_Setup.exe...
)

echo.
echo ==================================================
echo   SUCCESS! Release outputs in: %~dp0Release\
echo   - BasmagyPro_Portable.exe
echo   - BasmagyPro_Setup.exe
echo ==================================================
pause
