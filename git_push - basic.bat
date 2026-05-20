@echo off
title Script Push Branch 'basic' - To Tham Dinh 2026
chcp 65001 > nul

echo =======================================================
echo     TIẾN TRÌNH ĐẨY CODE LÊN NHÁNH 'basic'
echo =======================================================
echo.

:: 1. Di chuyển vào thư mục dự án
cd /d "F:\Driver D\TaskApp_winui3\TaskApp_WinUI3"

:: 2. Kiểm tra/Khởi tạo Git
if not exist ".git" (
    git init
)

:: 3. Thiết lập Remote (nếu chưa có)
git remote add origin https://github.com/nguyenhieuanhspkt/TaskApp_WinUi3.git 2>nul

:: 4. Tạo và chuyển sang nhánh 'basic'
echo Đang chuyển sang nhánh 'basic'...
git checkout -b basic 2>nul || git checkout basic

:: 5. Gom dữ liệu và tạo Commit
echo Đang quét dữ liệu...
git add .
set datetime=%date% %time%
echo Đang đóng gói Commit trên nhánh 'basic'...
git commit -m "Cập nhật TaskApp lên nhánh basic - Ngày %datetime%"

:: 6. Đẩy nhánh 'basic' lên GitHub
echo Đang đẩy nhánh 'basic' lên GitHub...
git push -u origin basic -f

echo.
echo =======================================================
echo    [HOÀN THÀNH] Code đã nằm trên nhánh 'basic'
echo =======================================================
echo.
pause