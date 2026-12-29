@echo off
chcp 65001 >nul
set "EXE_V123=%~dp0bin\Release-v1.2.3\GeminiCatPet.exe"
set "EXE_V122=%~dp0bin\Release-v1.2.2\GeminiCatPet.exe"
set "EXE_V121=%~dp0bin\Release-v1.2.1\GeminiCatPet.exe"
set "EXE_DEF=%~dp0bin\Release\net7.0-windows\GeminiCatPet.exe"

if exist "%EXE_V123%" (
    start "" "%EXE_V123%"
    exit /b 0
)
if exist "%EXE_V122%" (
    start "" "%EXE_V122%"
    exit /b 0
)
if exist "%EXE_V121%" (
    start "" "%EXE_V121%"
    exit /b 0
)
if not exist "%EXE_DEF%" (
    echo 正在编译 Gemini 猫娘桌宠...
    dotnet build "%~dp0GeminiCatPet.csproj" -c Release
)
start "" "%EXE_DEF%"
