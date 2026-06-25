import json
import models
from fastapi import FastAPI, Depends, HTTPException
from fastapi.middleware.cors import CORSMiddleware
from sqlalchemy.orm import Session
from database import engine, SessionLocal
from sync import sync_onedrive_to_db

# 1. Khởi tạo cấu trúc bảng SQLite (Nếu chưa có file tasks.db sẽ tự sinh ra)
models.Base.metadata.create_all(bind=engine)

app = FastAPI(title="Backend To Tham Dinh - EVN VT4")

# 2. Cấu hình CORS để app WinUI 3 có thể gọi API mượt mà không bị chặn
app.add_middleware(
    CORSMiddleware,
    allow_origins=["*"],  # Cho phép tất cả các nguồn kết nối đến
    allow_credentials=True,
    allow_methods=["*"],
    allow_headers=["*"],
)

# 3. Hàm phụ thuộc (Dependency) để quản lý đóng/mở kết nối Database an toàn
def get_db():
    db = SessionLocal()
    try:
        yield db
    finally:
        db.close()

# 4. 🔄 Luồng kích hoạt tự động đồng bộ dữ liệu ngay khi bật main.py
@app.on_event("startup")
def startup_event():
    db = SessionLocal()
    try:
        # Triệu hồi hàm thông minh từ sync.py quét folder Năm 2025, 2026 đổ vào DB
        sync_onedrive_to_db(db)
    except Exception as e:
        print(f"❌ Có lỗi xảy ra trong quá trình đồng bộ lúc khởi động: {str(e)}")
    finally:
        db.close()

# 5. 📬 API lấy toàn bộ danh sách gói thầu trả về cho giao diện WinUI 3
@app.get("/api/tasks")
def get_all_tasks(db: Session = Depends(get_db)):
    try:
        # Tự động đồng bộ dữ liệu từ JSON trên OneDrive vào database trước khi truy vấn
        try:
            sync_onedrive_to_db(db)
        except Exception as sync_err:
            print(f"⚠️ Không thể tự động đồng bộ khi nhận request API: {str(sync_err)}")

        # Truy vấn toàn bộ dữ liệu từ bảng SQLite
        tasks = db.query(models.TaskModel).order_by(
            models.TaskModel.year.desc(), 
            models.TaskModel.id.desc()
        ).all()
        
        result = []
        for task in tasks:
            # Giải mã chuỗi text lưu trong DB ngược lại thành mảng/object JSON 
            try:
                history_data = json.loads(task.history) if task.history else []
            except:
                history_data = []

            try:
                final_report_data = json.loads(task.final_report) if task.final_report else {}
            except:
                final_report_data = {}

            # Ráp thành cấu trúc dữ liệu chuẩn trả về cho frontend
            result.append({
                "id": task.id,
                "year": task.year,
                "folder": task.folder,
                "title": task.title,
                "group_id": task.group_id,
                "category": task.category,
                "status": task.status,
                "author": task.author,
                "start_date": task.start_date,
                "due_date": task.due_date,
                "deadline": task.deadline,
                "pending_reason": task.pending_reason,
                "history": history_data,
                "final_report": final_report_data
            })
            
        return result
    except Exception as e:
        raise HTTPException(status_code=500, detail=f"Lỗi truy vấn dữ liệu: {str(e)}")

# 6. Lệnh chạy test nhanh nội bộ (Nếu chạy trực tiếp file bằng lệnh python main.py)
if __name__ == "__main__":
    import uvicorn
    uvicorn.run("main:app", host="0.0.0.0", port=8000, reload=True)