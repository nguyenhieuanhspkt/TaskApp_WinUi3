@echo off
title Kich Hoat Backend FastAPI - To Tham Dinh 2026
chcp 65001 > nul

echo =======================================================
echo       TIẾN TRÌNH KHỞI ĐỘNG SERVER BACKEND PYTHON
echo =======================================================
echo.

:: 1. Nhảy vào đúng thư mục Backend (nơi chứa file main.py và folder env)
cd /d "F:\Driver D\TaskApp_winui3\TaskApp_WinUI3\Backend"

:: 2. Kiểm tra xem file uvicorn.exe có nằm trong môi trường ảo không
if not exist "env\Scripts\uvicorn.exe" (
    echo [LỖI] Không tìm thấy trình chạy uvicorn trong môi trường ảo tại:
    echo %cd%\env\Scripts\uvicorn.exe
    echo Bác kiểm tra lại xem folder env có nằm đúng vị trí không nhé.
    echo.
    pause
    exit
)

:: 3. Thông báo và kích hoạt thẳng không qua trung gian
echo [OK] Đã tìm thấy môi trường ảo env.
echo Đang kích hoạt luồng và mở cổng API (Port 8000)...
echo.
echo -------------------------------------------------------
echo  SERVER ĐANG CHẠY! BÁC GIỮ CỬA SỔ NÀY ĐỂ APP KẾT NỐI.
echo  Muốn tắt Server: Bấm tổ hợp phím Ctrl + C hoặc tắt bảng này.
echo -------------------------------------------------------
echo.

:: MẸO CHÍ MẠNG: Gọi trực tiếp uvicorn từ trong env để tránh bị kẹt luồng file .bat
"env\Scripts\uvicorn.exe" main:app --reload --host 0.0.0.0 --port 8000

pause