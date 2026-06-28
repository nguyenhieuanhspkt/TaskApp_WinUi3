@echo off
title Publish TaskApp WinUI 3 (Unpackaged)
chcp 65001 > nul

echo =======================================================
echo    BẮT ĐẦU XUẤT BẢN ỨNG DỤNG DẠNG UNPACKAGED (UNPACK)
echo =======================================================
echo.

echo Đang tiến hành xuất bản bản Release độc lập (Self-Contained)...
dotnet publish .\TaskApp_WinUI3.csproj -c Release -r win-x64 -p:PublishReadyToRun=true -p:PublishSingleFile=false -p:WindowsPackageType=None --self-contained true

if %errorlevel% neq 0 (
    echo.
    echo [LỖI] Xuất bản ứng dụng dạng Unpackaged thất bại!
    goto end
)

echo.
echo =======================================================
echo   [XUẤT BẢN THÀNH CÔNG]
echo   Đường dẫn thư mục chứa file chạy độc lập (.exe):
echo   %~dp0bin\x64\Release\net8.0-windows10.0.19041.0\win-x64\publish\
echo =======================================================

:end
echo.
pause
