@echo off
chcp 65001 >nul
set "EXE=%~dp0bin\Release\net7.0-windows\GeminiCatPet.exe"
if not exist "%EXE%" (
    echo 正在编译 Gemini 猫娘桌宠...
    dotnet build "%~dp0GeminiCatPet.csproj" -c Release
)
start "" "%EXE%"
