@echo off
title Publish TaskApp WinUI 3 (Packaged MSIX)

echo =======================================================
echo    BAT DAU DONG GOI UNG DUNG DANG PACKAGED (MSIX)
echo =======================================================
echo.

:: 1. Cau hinh cac duong dan co dinh
set PROJECT_PATH=.\TaskApp_WinUI3.csproj
set CERT_PATH=D:\OneDrive_Hieuna\OneDrive - EVN\To Tham dinh\Nam 2026\TaskApp\Certificate.pfx

:: 2. Nhap mat khau
set /p cert_password="Nhap mat khau cho Certificate (Bo trong neu khong co): "

echo.
echo Dang dong goi ung dung voi chung chi tu ky...

:: 3. Chay lenh build (Boc nhay kep vao bien thay vi boc vao tham so)
if "%cert_password%"=="" (
    dotnet publish "%PROJECT_PATH%" -c Release -r win-x64 -p:WindowsPackageType=MSIX -p:GenerateAppxPackageOnBuild=true -p:PackageCertificateKeyFile="%CERT_PATH%"
) else (
    dotnet publish "%PROJECT_PATH%" -c Release -r win-x64 -p:WindowsPackageType=MSIX -p:GenerateAppxPackageOnBuild=true -p:PackageCertificateKeyFile="%CERT_PATH%" -p:PackageCertificatePassword=%cert_password%
)

:: 4. Kiem tra ket qua
if %errorlevel% neq 0 (
    echo.
    echo [LOI] Dong goi ung dung MSIX that bai!
    goto end
)

echo.
echo =======================================================
echo   [DONG GOI THANH CONG]
echo   Bo cai dat MSIX da duoc tao thanh cong!
echo   Duong dan kiem tra goi cai dat:
echo   %~dp0AppPackages\
echo =======================================================

:end
echo.
pause