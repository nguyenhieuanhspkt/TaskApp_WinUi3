from sqlalchemy import Column, Integer, String, Text
from database import Base

class TaskModel(Base):
    __tablename__ = "tasks"

    # Đặt cả 2 thằng này là primary_key=True để tạo khóa phức hợp chống trùng chéo năm
    id = Column(Integer, primary_key=True, index=True)
    year = Column(Integer, primary_key=True, index=True) 
    
    folder = Column(String, nullable=True)
    title = Column(Text, nullable=True)
    group_id = Column(String, nullable=True)
    category = Column(String, nullable=True)
    status = Column(String, nullable=True)
    author = Column(String, nullable=True)
    start_date = Column(String, nullable=True)
    due_date = Column(String, nullable=True)
    deadline = Column(String, nullable=True)
    pending_reason = Column(String, nullable=True)
    history = Column(Text, nullable=True)
    final_report = Column(Text, nullable=True)