# Tools/export_weekly_report.py
import os
import sys
import re
from datetime import datetime

def main():
    # Cài đặt encoding utf-8 để hiển thị tiếng Việt
    sys.stdout.reconfigure(encoding='utf-8', errors='replace')
    sys.stderr.reconfigure(encoding='utf-8', errors='replace')

    if len(sys.argv) < 4:
        print("FAIL: Thiếu tham số.")
        sys.exit(1)

    root_folder = sys.argv[1] # D:\onedrive_hieuna\OneDrive - EVN\Tổ Thẩm định
    year = sys.argv[2]        # 2026
    json_path = sys.argv[3]   # D:\onedrive_hieuna\OneDrive - EVN\Tổ Thẩm định\Năm 2026\TaskApp\tasks.json

    python_project_dir = r"D:\TaskApp_kiet\TaskApp"
    if python_project_dir not in sys.path:
        sys.path.insert(0, python_project_dir)

    output_dir = os.path.join(root_folder, f"Năm {year}", "TaskApp")
    os.makedirs(output_dir, exist_ok=True)
    output_filename = os.path.join(output_dir, "reportTuan.xlsx")

    # 1. Kiểm tra khóa file trước khi chạy
    if os.path.exists(output_filename):
        try:
            os.remove(output_filename)
        except OSError:
            print("FAIL: File reportTuan.xlsx đang được mở bởi ứng dụng khác (Excel). Vui lòng đóng lại trước khi xuất.")
            sys.exit(1)

    # 2. Monkeypatch os.startfile để chặn Python tự động mở file
    os.startfile = lambda x: None

    try:
        # Tự động cài đặt xlsxwriter nếu chưa có
        try:
            import xlsxwriter
        except ImportError:
            import subprocess
            subprocess.check_call([sys.executable, "-m", "pip", "install", "xlsxwriter"])
            import xlsxwriter

        # Import weeklyconfig và ghi đè cấu hình động
        import weeklyreport.weeklyconfig as config
        config.JSON_FILE_PATH = json_path
        config.OUTPUT_FILENAME = output_filename

        from weeklyreport.main import WeeklyReportExporter
        exporter = WeeklyReportExporter(root_folder, int(year))
        exporter.json_path = json_path
        exporter.export()

        # 3. Kiểm tra xem file có thực sự được tạo hay không (trường hợp không có task nào hoạt động)
        if not os.path.exists(output_filename):
            print("FAIL: Không có hồ sơ nào hoạt động trong tuần này để xuất báo cáo.")
            sys.exit(1)

        print(f"SUCCESS: {output_filename}")
    except Exception as e:
        print(f"FAIL: {e}")
        sys.exit(1)

if __name__ == "__main__":
    main()
