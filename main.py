import os
from datetime import datetime
from typing import List, Optional
from fastapi import FastAPI, HTTPException, Depends
from fastapi.middleware.cors import CORSMiddleware
from pydantic import BaseModel
from sqlalchemy import create_engine, Column, Integer, String, DateTime, ForeignKey, text
from sqlalchemy.ext.declarative import declarative_base
from sqlalchemy.orm import sessionmaker, Session, relationship

# ========================================================
# 1. CẤU HÌNH DATABASE SQLITE (CHẠY TRỰC TIẾP TRÊN WINDOWS)
# ========================================================
# File database 'taskapp.db' sẽ tự sinh ngay tại thư mục chứa file main.py này
DATABASE_URL = "sqlite:///./taskapp.db"

# Kết nối SQLite và bật WAL Mode để nhiều người trong phòng kết nối không bị lock file
engine = create_engine(DATABASE_URL, connect_args={"check_same_thread": False})
with engine.connect() as connection:
    connection.execute(text("PRAGMA journal_mode=WAL;"))

SessionLocal = sessionmaker(autocommit=False, autoflush=False, bind=engine)
Base = declarative_base()

# ========================================================
# 2. ĐỊNH NGHĨA CƠ SỞ DỮ LIỆU 3 BẢNG QUAN HỆ (SQLALCHMEY MODELS)
# ========================================================
class UserModel(Base):
    __tablename__ = "users"
    id = Column(Integer, primary_key=True, index=True)
    username = Column(String, unique=True, index=True)
    full_name = Column(String)
    role = Column(String)

class TaskItemModel(Base):
    __tablename__ = "tasks"
    id = Column(Integer, primary_key=True, index=True)
    ten_goi_thau = Column(String, index=True)
    du_an = Column(String)
    trang_thai = Column(String, default="Chưa xong")
    thu_muc_con = Column(String)
    
    # Quan hệ 1 - Nhiều: 1 gói thầu có nhiều ý kiến thẩm định con
    comments = relationship("TaskCommentModel", back_populates="task", cascade="all, delete-orphan")

class TaskCommentModel(Base):
    __tablename__ = "task_comments"
    id = Column(Integer, primary_key=True, index=True)
    task_id = Column(Integer, ForeignKey("tasks.id"))
    noi_dung = Column(String)
    created_at = Column(DateTime, default=datetime.now)
    
    task = relationship("TaskItemModel", back_populates="comments")

# Tạo cấu trúc bảng tự động nếu chưa có
Base.metadata.create_all(bind=engine)

# ========================================================
# 3. ĐỊNH NGHĨA PHÂN LỚP DỮ LIỆU ĐẦU RA CHUẨN (PYDANTIC SCHEMAS)
# ========================================================
class CommentBase(BaseModel):
    noi_dung: str
    class Config:
        from_attributes = True

class TaskItemResponse(BaseModel):
    id: int
    ten_goi_thau: str
    du_an: str
    trang_thai: str
    thu_muc_con: str

    class Config:
        from_attributes = True # Cho phép ép kiểu mượt mà từ SQLAlchemy sang JSON

# ========================================================
# 4. KHỞI TẠO ĐỐI TƯỢNG FASTAPI & CẤU HÌNH THÔNG MẠNG LAN
# ========================================================
app = FastAPI(title="TaskApp Backend - Tổ Thẩm Định 2026")

# Mở toang cổng CORS để ứng dụng WinUI 3 từ các máy trạm trong phòng gọi tới không bị chặn
app.add_middleware(
    CORSMiddleware,
    allow_origins=["*"],
    allow_credentials=True,
    allow_methods=["*"],
    allow_headers=["*"],
)

# Hàm lấy Session kết nối nhanh đến Database
def get_db():
    db = SessionLocal()
    try:
        yield db
    finally:
        db.close()

# ========================================================
# 5. CÁC ENDPOINT API CẤP DĨA CHO WINUI 3 BỐC DỮ LIỆU
# ========================================================

@app.get("/api/tasks", response_model=List[TaskItemResponse])
def get_all_tasks(db: Session = Depends(get_db)):
    """API lấy toàn bộ danh sách gói thầu để đổ lên giao diện WinUI 3"""
    tasks = db.query(TaskItemModel).all()
    return tasks

# Tạo sẵn một bản ghi mẫu để test đường truyền ngay khi bật app lần đầu
@app.on_event("startup")
def init_mock_data():
    db = SessionLocal()
    if db.query(TaskItemModel).count() == 0:
        mock_task = TaskItemModel(
            ten_goi_thau="SCTX 2026 - Đợt 4 - Đơn nguyên S3",
            du_an="Sửa chữa thường xuyên Nhà máy",
            trang_thai="Chưa xong",
            # Đây là cái đuôi thư mục sẽ tự động nối với đường dẫn gốc OneDrive của từng người
            thu_muc_con=r"\SCTX_2026\Dot_4_S3" 
        )
        db.add(mock_task)
        db.commit()
    db.close()