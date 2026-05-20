@echo off
title Kich Hoat Backend FastAPI - To Tham Dinh 2026
chcp 65001 > nul

echo =======================================================
echo      TIẾN TRÌNH KHỞI ĐỘNG SERVER BACKEND PYTHON
echo =======================================================
echo.

:: 1. Nhảy vào đúng thư mục Backend (nơi chứa file main.py và folder env)
cd /d "F:\Driver D\TaskApp_winui3\TaskApp_WinUI3\Backend"

:: 2. Kiểm tra xem môi trường ảo env có nằm ở đây không
if not exist "env\Scripts\activate.bat" (
    echo [LỖI] Không tìm thấy thư mục môi trường ảo env tại:
    echo %cd%\env
    echo Bác kiểm tra lại xem folder env có nằm chung hàng với file main.py không nhé.
    echo.
    pause
    exit
)

:: 3. Kích hoạt môi trường ảo và nổ máy Server Uvicorn
echo [OK] Đã tìm thấy môi trường ảo env.
echo Đang kích hoạt luồng và mở cổng API (Port 8000)...
echo.
echo -------------------------------------------------------
echo  SERVER ĐANG CHẠY! BÁC GIỮ CỬA SỔ NÀY ĐỂ APP KẾT NỐI.
echo  Muốn tắt Server: Bấm tổ hợp phím Ctrl + C hoặc tắt bảng này.
echo -------------------------------------------------------
echo.

:: Gọi file kích hoạt môi trường ảo và chạy thẳng uvicorn
call env\Scripts\activate.bat
uvicorn main:app --reload --host 0.0.0.0 --port 8000

pause