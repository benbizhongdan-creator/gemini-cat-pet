@echo off
chcp 65001 >nul
set "EXE_V113=%~dp0bin\Release-v1.1.3\GeminiCatPet.exe"
set "EXE_V112=%~dp0bin\Release-v1.1.2\GeminiCatPet.exe"
set "EXE_V111=%~dp0bin\Release-v1.1.1\GeminiCatPet.exe"
set "EXE_V11=%~dp0bin\Release-v1.1.0\GeminiCatPet.exe"
set "EXE_DEF=%~dp0bin\Release\net7.0-windows\GeminiCatPet.exe"

if exist "%EXE_V113%" (
    start "" "%EXE_V113%"
    exit /b 0
)
if exist "%EXE_V112%" (
    start "" "%EXE_V112%"
    exit /b 0
)
if exist "%EXE_V111%" (
    start "" "%EXE_V111%"
    exit /b 0
)
if exist "%EXE_V11%" (
    start "" "%EXE_V11%"
    exit /b 0
)
if not exist "%EXE_DEF%" (
    echo 正在编译 Gemini 猫娘桌宠...
    dotnet build "%~dp0GeminiCatPet.csproj" -c Release
)
start "" "%EXE_DEF%"
