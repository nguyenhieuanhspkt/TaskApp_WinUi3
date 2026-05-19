@echo off
chcp 65001 > nul
set "OUTPUT_FILE=structure.txt"

echo ======================================================== > %OUTPUT_FILE%
echo   BÁO CÁO TỔNG THỂ CẤU TRÚC VÀ NAMESPACE DỰ ÁN TASKAPP >> %OUTPUT_FILE%
echo ======================================================== >> %OUTPUT_FILE%
echo. >> %OUTPUT_FILE%

echo [1] CÂY THƯ MỤC DỰ ÁN (Bỏ qua thư mục rác bin/obj): >> %OUTPUT_FILE%
echo -------------------------------------------------------- >> %OUTPUT_FILE%
tree /F | findstr /V /I /C:"obj" /C:"bin" /C:".vs" /C:"packages" >> %OUTPUT_FILE%
echo. >> %OUTPUT_FILE%

echo [2] CHI TIẾT ĐỊNH DANH NAMESPACE CỦA CÁC FILE .CS: >> %OUTPUT_FILE%
echo -------------------------------------------------------- >> %OUTPUT_FILE%

for /R %%G in (*.cs) do (
    echo %%G | findstr /V /I /C:"obj" /C:"bin" /C:".vs" > nul
    if errorlevel 1 (
        rem Bỏ qua file trong thư mục tạm
    ) else (
        echo + File: %%~nxG >> %OUTPUT_FILE%
        findstr /C:"namespace" "%%G" >> %OUTPUT_FILE%
        echo ------------------------------------ >> %OUTPUT_FILE%
    )
)

echo ======================================================== >> %OUTPUT_FILE%
echo ĐÃ XUẤT BÁO CÁO THÀNH CÔNG RA FILE STRUCTURE.TXT
echo Bấm phím bất kỳ để đóng cửa sổ.
pause > nul