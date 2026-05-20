@echo off
title Script Tu Dong Push Git - To Tham Dinh 2026
chcp 65001 > nul

echo =======================================================
echo      TIẾN TRÌNH TỰ ĐỘNG ĐẨY CODE LÊN GITHUB
echo =======================================================
echo.

:: 1. Di chuyển vào thư mục dự án của bác
cd /d "F:\Driver D\TaskApp_winui3\TaskApp_WinUI3"

:: 2. Kiểm tra kho Git
if not exist ".git" (
    echo [THÔNG BÁO] Chưa tìm thấy kho Git cục bộ. Tiến hành khởi tạo mới...
    git init
    echo.
)

:: 3. Thiết lập Remote và Nhánh chuẩn (Bỏ hẳn đoạn del bin/obj gầy lỗi)
git remote remove origin 2>nul
git remote add origin https://github.com/nguyenhieuanhspkt/TaskApp_WinUi3.git
git branch -M main

:: 4. Gom dữ liệu và tạo Commit
echo 1. Đang quét dữ liệu mã nguồn...
git add .
echo [OK] Đã gom xong.
echo.

set datetime=%date% %time%
echo 2. Đang đóng gói Commit...
git commit -m "Cập nhật TaskApp WinUI 3 thông sàn API FastAPI - Ngày %datetime%"
echo.

:: 5. Đẩy thẳng lên GitHub
echo 3. Đang đẩy dữ liệu lên đám mây GitHub...
git push -u origin main -f

echo.
echo =======================================================
echo    [HOÀN THÀNH] Toàn bộ code đã yên vị trên GitHub!
echo =======================================================
echo.
pause