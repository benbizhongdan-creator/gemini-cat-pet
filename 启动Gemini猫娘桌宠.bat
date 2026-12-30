@echo off
setlocal
set "ROOT=%~dp0"
set "APP_DIR=%ROOT%bin\Release\net7.0-windows"
set "APP_EXE=%APP_DIR%\GeminiCatPet.exe"
set "STAGE_DIR=%ROOT%bin\_staged_update"

REM 1. Close running GeminiCatPet.exe cleanly before in-place update
taskkill /IM GeminiCatPet.exe /T >nul 2>&1
ping -n 2 127.0.0.1 >nul
taskkill /F /IM GeminiCatPet.exe /T >nul 2>&1
ping -n 2 127.0.0.1 >nul

REM 2. Apply staged update in-place (preserve user config.json) and remove staging dir
if exist "%STAGE_DIR%\GeminiCatPet.exe" (
    if not exist "%APP_DIR%" mkdir "%APP_DIR%"
    robocopy "%STAGE_DIR%" "%APP_DIR%" /E /XF config.json clipboard_history.json formulas.json /R:3 /W:1 /NFL /NDL /NJH /NJS /NC /NS >nul
    rmdir /S /Q "%STAGE_DIR%" >nul 2>&1
)

REM 3. Clean up any legacy Release-v* folders to save disk space
for /d %%D in ("%ROOT%bin\Release-v*") do (
    rmdir /S /Q "%%~fD" >nul 2>&1
)

REM 4. Build if main exe is missing
if not exist "%APP_EXE%" (
    echo Building GeminiCatPet...
    dotnet build "%ROOT%GeminiCatPet.csproj" -c Release
    if errorlevel 1 (
        echo Build failed! Press any key to exit...
        pause
        exit /b 1
    )
)

REM 5. Launch the single permanent GeminiCatPet.exe
start "" /D "%APP_DIR%" "%APP_EXE%"
exit /b 0
