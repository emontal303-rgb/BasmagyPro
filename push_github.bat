@echo off
chcp 65001 >nul
cd /d "%~dp0"

set "REPO_URL=https://github.com/emontal303-rgb/BasmagyPro"

echo ==========================================
echo   BasmagyPro - Push to GitHub
echo ==========================================
echo.

git status --short
echo.

set "HAS_CHANGES="
for /f "delims=" %%i in ('git status --porcelain') do set "HAS_CHANGES=1"

if defined HAS_CHANGES (
    set /p COMMIT_MSG=Enter commit message ^(or press Enter for default^): 
    if "%COMMIT_MSG%"=="" set "COMMIT_MSG=Update BasmagyPro"
    git add .
    git commit -m "%COMMIT_MSG%"
)

echo.
echo Pushing to %REPO_URL% ...
git push -u origin main

if errorlevel 1 (
    echo.
    echo [ERROR] Push failed. Please check your GitHub login and try again.
    pause
    exit /b 1
)

echo.
echo Push succeeded! Opening repository in Chrome...
start chrome "%REPO_URL%" 2>nul || start "" "%REPO_URL%"
pause
