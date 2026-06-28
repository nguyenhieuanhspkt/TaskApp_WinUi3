@echo off
title Publish TaskApp WinUI 3 (Packaged MSIX)
chcp 65001 > nul

echo =======================================================
echo    BẮT ĐẦU ĐÓNG GÓI ỨNG DỤNG DẠNG PACKAGED (MSIX)
echo =======================================================
echo.

set /p cert_password="Nhập mật khẩu cho Certificate (bỏ trống nếu không có): "

echo.
echo Đang đóng gói ứng dụng với chứng chỉ tự ký...
dotnet publish .\TaskApp_WinUI3.csproj -c Release -r win-x64 -p:WindowsPackageType=MSIX -p:PackageCertificateKeyFile="D:\OneDrive_Hieuna\OneDrive - EVN\Tổ Thẩm định\Năm 2026\TaskApp\Certificate.pfx" -p:PackageCertificatePassword="%cert_password%"

if %errorlevel% neq 0 (
    echo.
    echo [LỖI] Đóng gói ứng dụng MSIX thất bại!
    goto end
)

echo.
echo =======================================================
echo   [ĐÓNG GÓI THÀNH CÔNG]
echo   Bộ cài đặt MSIX đã được tạo thành công!
echo   Đường dẫn kiểm tra gói cài đặt:
echo   %~dp0AppPackages\
echo =======================================================

:end
echo.
pause
