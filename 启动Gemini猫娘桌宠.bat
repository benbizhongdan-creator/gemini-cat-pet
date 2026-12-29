@echo off
chcp 65001 >nul
set "APP_DIR=%~dp0bin\Release\net7.0-windows"
set "APP_EXE=%APP_DIR%\GeminiCatPet.exe"
set "STAGE_DIR=%~dp0bin\_staged_update"

:: 1. 若有旧进程正在运行，先温和关闭以便原地更新或避免重复弹窗
tasklist /FI "IMAGENAME eq GeminiCatPet.exe" 2>nul | find /I "GeminiCatPet.exe" >nul
if "%ERRORLEVEL%"=="0" (
    taskkill /IM GeminiCatPet.exe /T >nul 2>&1
    timeout /t 1 /nobreak >nul
    taskkill /F /IM GeminiCatPet.exe /T >nul 2>&1
)

:: 2. 若存在待替换更新包，原地覆盖到唯一主目录（保留用户 config.json），并删掉临时更新目录
if exist "%STAGE_DIR%\GeminiCatPet.exe" (
    if not exist "%APP_DIR%" mkdir "%APP_DIR%"
    robocopy "%STAGE_DIR%" "%APP_DIR%" /E /XF config.json /NFL /NDL /NJH /NJS /NC /NS >nul
    rmdir /S /Q "%STAGE_DIR%" >nul 2>&1
)

:: 3. 自动清理历史遗留的 Release-v* 旧版本目录，释放磁盘空间
for /d %%D in ("%~dp0bin\Release-v*") do (
    rmdir /S /Q "%%~fD" >nul 2>&1
)

:: 4. 若主程序不存在则自动编译到唯一主目录
if not exist "%APP_EXE%" (
    echo 正在编译 Gemini 猫娘桌宠...
    dotnet build "%~dp0GeminiCatPet.csproj" -c Release
)

start "" "%APP_EXE%"
exit /b 0
