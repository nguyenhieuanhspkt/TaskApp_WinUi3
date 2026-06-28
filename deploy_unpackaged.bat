@echo off
title Publish TaskApp WinUI 3 (Unpackaged)
chcp 65001 > nul

echo =======================================================
echo     BAT DAU XUAT BAN UNG DUNG DANG UNPACKAGED (UNPACK)
echo =======================================================
echo.

echo Dang tien hanh xuat ban ban Release doc lap (Self-Contained)...
dotnet publish .\TaskApp_WinUI3.csproj -c Release -r win-x64 -p:PublishReadyToRun=true -p:PublishSingleFile=false -p:WindowsPackageType=None --self-contained true

if %errorlevel% neq 0 (
    echo.
    echo [LOI] Xuat ban ung dung dang Unpackaged that bai!
    goto end
)

echo.
echo =======================================================
echo    [XUAT BAN THANH CONG]
echo    Duong dan thu muc chua file chay doc lap (.exe):
echo    %~dp0bin\x64\Release\net8.0-windows10.0.19041.0\win-x64\publish\
echo =======================================================

:end
echo.
pause