# Tools/export_report.py
import os
import sys
import re
from datetime import datetime

def _days_between(d1, d2):
    try:
        return str(abs((datetime.strptime(d1, "%d/%m/%Y") - datetime.strptime(d2, "%d/%m/%Y")).days))
    except Exception:
        return "..."

def main():
    # Cài đặt encoding utf-8 để hiển thị tiếng Việt
    sys.stdout.reconfigure(encoding='utf-8', errors='replace')
    sys.stderr.reconfigure(encoding='utf-8', errors='replace')

    if len(sys.argv) < 9:
        print("FAIL: Thiếu tham số.")
        sys.exit(1)
        
    root_folder = sys.argv[1]
    task_year = sys.argv[2]
    task_folder = sys.argv[3]
    task_title = sys.argv[4]
    start_date = sys.argv[5]
    first_sent_date = sys.argv[6]
    completion_date = sys.argv[7]
    final_report_date = sys.argv[8]

    template_path = os.path.join(root_folder, f"Năm {task_year}", "TaskApp", "Mẫu 01_TTD.docx")
    if not os.path.exists(template_path):
        print(f"FAIL: Không tìm thấy file mẫu Word tại {template_path}")
        sys.exit(1)

    task_path = os.path.join(root_folder, f"Năm {task_year}", task_folder)
    os.makedirs(task_path, exist_ok=True)
    
    safe_title = re.sub(r'[\\/*?:"<>|]', "-", task_title or "Bao_cao")
    dest_file = os.path.join(task_path, f"Mau_01_TTD_{safe_title}.docx")

    try:
        # Tự động cài đặt docxtpl nếu chưa có
        try:
            from docxtpl import DocxTemplate
        except ImportError:
            import subprocess
            subprocess.check_call([sys.executable, "-m", "pip", "install", "docxtpl"])
            from docxtpl import DocxTemplate

        doc = DocxTemplate(template_path)
        context = {
            "title": task_title,
            "start_date": start_date,
            "first_sent_date": first_sent_date,
            "completion_date": completion_date,
            "final_report_date": final_report_date,
            "diff_1_2": _days_between(start_date, first_sent_date),
            "diff_3_4": _days_between(completion_date, final_report_date)
        }
        doc.render(context)
        doc.save(dest_file)
        print(f"SUCCESS: {dest_file}")
    except Exception as e:
        print(f"FAIL: {e}")
        sys.exit(1)

if __name__ == "__main__":
    main()
