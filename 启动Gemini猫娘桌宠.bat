@echo off
chcp 65001 >nul
set "EXE_V140=%~dp0bin\Release-v1.4.0\GeminiCatPet.exe"
set "EXE_V131=%~dp0bin\Release-v1.3.1\GeminiCatPet.exe"
set "EXE_V130=%~dp0bin\Release-v1.3.0\GeminiCatPet.exe"
set "EXE_DEF=%~dp0bin\Release\net7.0-windows\GeminiCatPet.exe"

if exist "%EXE_V140%" (
    start "" "%EXE_V140%"
    exit /b 0
)
if exist "%EXE_V131%" (
    start "" "%EXE_V131%"
    exit /b 0
)
if exist "%EXE_V130%" (
    start "" "%EXE_V130%"
    exit /b 0
)
if not exist "%EXE_DEF%" (
    echo 正在编译 Gemini 猫娘桌宠...
    dotnet build "%~dp0GeminiCatPet.csproj" -c Release
)
start "" "%EXE_DEF%"
