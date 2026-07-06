@echo off
title Publish TaskApp WinUI 3 (Unpackaged)
chcp 65001 > nul

echo =======================================================
echo     BAT DAU XUAT BAN UNG DUNG DANG UNPACKAGED (UNPACK)
echo =======================================================
echo.

echo [B0] Dong cac tien trinh dang chay ngam (neu co)...
taskkill /f /im transfer_server.exe >nul 2>&1
taskkill /f /im TaskApp_WinUI3.exe >nul 2>&1
echo.

echo [B1] Kiem tra file transfer_server.exe...
if exist "%~dp0Tools\transfer_server.exe" (
    echo [INFO] Tim thay Tools\transfer_server.exe, bo qua buoc dong goi PyInstaller de tiet kiem thoi gian.
) else (
    echo [INFO] Khong tim thay Tools\transfer_server.exe. Tien hanh dong goi bang PyInstaller...
    pyinstaller --onefile --distpath Tools --name transfer_server --noconsole --exclude-module matplotlib --exclude-module numpy --exclude-module notebook --exclude-module pandas --exclude-module scipy "transfer_server.py"
    if %errorlevel% neq 0 (
        echo [LOI] Dong goi transfer_server.exe that bai!
        goto end
    )
)
echo.

echo [B2] Xuat ban ung dung Release Self-Contained...
if exist "%~dp0Publish" (
    echo [CLEAN] Dang xoa thu muc Publish cu...
    rd /s /q "%~dp0Publish"
)
dotnet publish .\TaskApp_WinUI3.csproj -c Release -r win-x64 -p:PublishReadyToRun=true -p:PublishSingleFile=false -p:WindowsPackageType=None --self-contained true -o "%~dp0Publish"

if %errorlevel% neq 0 (
    echo.
    echo [LOI] Xuat ban ung dung dang Unpackaged that bai!
    goto end
)

echo.
echo =======================================================
echo    [XUAT BAN THANH CONG]
echo    Duong dan thu muc chua file chay doc lap (.exe):
echo    %~dp0Publish\
echo =======================================================
explorer.exe "%~dp0Publish"

:end
echo.
pause