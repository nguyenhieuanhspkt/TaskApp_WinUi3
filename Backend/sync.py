import os
import json
from datetime import datetime, timedelta
from sqlalchemy.orm import Session
from models import TaskModel

# 📌 ĐƯỜNG DẪN THƯ MỤC GỐC ONEDRIVE EVN CỦA BÁC
ROOT_FOLDER = r"D:\onedrive_hieuna\OneDrive - EVN\Tổ Thẩm định"

def excel_date_to_str(excel_date_val):
    """
    Tự động dịch số ngày Excel (45855) hoặc chuỗi ngày dài sang chuẩn YYYY-MM-DD
    """
    if not excel_date_val:
        return ""
    
    try:
        if isinstance(excel_date_val, (int, float)) or (isinstance(excel_date_val, str) and excel_date_val.isdigit()):
            days = int(excel_date_val)
            start_date = datetime(1899, 12, 30)
            actual_date = start_date + timedelta(days=days)
            return actual_date.strftime("%Y-%m-%d")
    except:
        pass

    if isinstance(excel_date_val, str) and len(excel_date_val) >= 10:
        if "-" in excel_date_val[:10]:
            return excel_date_val[:10]
            
    return str(excel_date_val)

def sync_onedrive_to_db(db: Session):
    print("\n=======================================================")
    print(" 🔄 BẮT ĐẦU ĐỒNG BỘ DATA TỪ ONEDRIVE EVN VÀO SQLITE...")
    print("=======================================================")
    
    if not os.path.exists(ROOT_FOLDER):
        print(f"❌ Không tìm thấy thư mục Tổ Thẩm định tại: {ROOT_FOLDER}")
        print("👉 Bác vui lòng kiểm tra lại ổ D hoặc tài khoản OneDrive EVN xem có bị ngắt kết nối không nhé.")
        return

    # Danh sách các năm cần đồng bộ quét qua
    years_to_sync = [2025, 2026]

    for year_val in years_to_sync:
        # Tự động ráp đường dẫn chuẩn: D:\onedrive_hieuna\OneDrive - EVN\Tổ Thẩm định\Năm 2025\TaskApp\tasks.json
        json_path = os.path.join(ROOT_FOLDER, f"Năm {year_val}", "TaskApp", "tasks.json")

        if os.path.exists(json_path):
            print(f"📂 Đang xử lý hồ sơ dữ liệu: {json_path}")
            try:
                with open(json_path, "r", encoding="utf-8") as f:
                    old_tasks = json.load(f)

                for task in old_tasks:
                    task_id = int(task.get("id"))
                    
                    # Ưu tiên lấy năm lưu trong task, nếu không có thì lấy theo thư mục năm
                    record_year = task.get("year")
                    task_year = int(record_year) if record_year else year_val

                    # Cơ chế chống trùng bản ghi: Check theo cặp (ID + Năm)
                    existing_task = db.query(TaskModel).filter(
                        TaskModel.id == task_id, 
                        TaskModel.year == task_year
                    ).first()

                    # Chuẩn hóa đống ngày tháng phức tạp của năm 2025
                    s_date = excel_date_to_str(task.get("start_date"))
                    d_date = excel_date_to_str(task.get("due_date"))
                    d_line = excel_date_to_str(task.get("deadline"))

                    # Ép mảng/object sang chuỗi JSON an toàn cho SQLite
                    history_str = json.dumps(task.get("history", []), ensure_ascii=False)
                    final_report_str = json.dumps(task.get("final_report", {}), ensure_ascii=False)

                    if not existing_task:
                        new_db_task = TaskModel(
                            id=task_id,
                            year=task_year,
                            folder=task.get("folder"),
                            title=task.get("title", "").strip(),
                            group_id=task.get("group_id", ""),     
                            category=task.get("category", "tham_tra"), # 2025 thiếu sẽ mặc định là tham_tra
                            status=task.get("status", "done"),
                            author=task.get("author", "Unknown"),
                            start_date=s_date,
                            due_date=d_date,
                            deadline=d_line,
                            pending_reason=task.get("pending_reason", ""),
                            history=history_str,
                            final_report=final_report_str
                        )
                        db.add(new_db_task)
                        print(f"   + [MỚI] Đã nạp gói thầu năm {task_year} - ID: {task_id}")
                    else:
                        # Nếu có rồi thì cập nhật đè thông tin mới nhất từ JSON vào DB
                        existing_task.title = task.get("title", "").strip()
                        existing_task.status = task.get("status", "done")
                        existing_task.group_id = task.get("group_id", "")
                        existing_task.category = task.get("category", "tham_tra")
                        existing_task.start_date = s_date
                        existing_task.due_date = d_date
                        existing_task.deadline = d_line
                        existing_task.pending_reason = task.get("pending_reason", "")
                        existing_task.history = history_str
                        existing_task.final_report = final_report_str

                db.commit()
            except Exception as e:
                print(f"❌ Lỗi xử lý file JSON năm {year_val}: {str(e)}")
                db.rollback()
        else:
            print(f"⚠️ Cảnh báo: Không tìm thấy file JSON tại đường dẫn: {json_path}")
                    
    print("=======================================================")
    print(" ✅ ĐỒNG BỘ THÀNH CÔNG TOÀN BỘ CƠ SỞ DỮ LIỆU EVN!")
    print("=======================================================\n")