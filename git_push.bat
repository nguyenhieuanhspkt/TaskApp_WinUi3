@echo off
title Script Tu Dong Push Git - To Tham Dinh 2026
chcp 65001 > nul

echo =======================================================
echo     TIẾN TRÌNH TỰ ĐỘNG ĐẨY CODE LÊN GITHUB
echo =======================================================
echo.

:: 1. Di chuyển vào thư mục dự án của bác
cd /d "F:\Driver D\TaskApp_winui3\TaskApp_WinUI3"

:: 2. Ép đóng tiến trình khóa file nếu có
taskkill /f /im TaskApp_WinUI3.exe 2>nul >nul

:: 3. BẢN CHẤT XỬ LÝ: Nếu chưa có thư mục .git, tự động khởi tạo luôn tại đây
if not exist ".git" (
    echo [THÔNG BÁO] Chưa tìm thấy kho Git cục bộ. Tiến hành khởi tạo mới...
    git init
    echo.
)

:: 4. Dọn dẹp bộ nhớ đệm
echo 2. Đang dọn dẹp bộ nhớ đệm cấu hình...
if exist "bin" del /s /q /f bin\* >nul 2>nul
if exist "obj" del /s /q /f obj\* >nul 2>nul
echo [OK] Dọn dẹp hoàn tất.
echo.

:: 5. Ép liên kết chuẩn xác vào link GitHub của bác
git remote remove origin 2>nul
git remote add origin https://github.com/nguyenhieuanhspkt/TaskApp_WinUi3.git
git branch -M main

:: 6. Gom dữ liệu và tạo Commit
echo 3. Đang quét dữ liệu mã nguồn...
git add .
echo [OK] Đã gom xong.
echo.

set datetime=%date% %time%
echo 4. Đang đóng gói Commit...
git commit -m "Cập nhật TaskApp WinUI 3 thông sàn API FastAPI - Ngày %datetime%"
echo.

:: 7. Đẩy thẳng lên GitHub
echo 5. Đang đẩy dữ liệu lên đám mây GitHub...
git push -u origin main -f

echo.
echo =======================================================
echo    [HOÀN THÀNH] Toàn bộ code đã yên vị trên GitHub!
echo =======================================================
echo.
pause