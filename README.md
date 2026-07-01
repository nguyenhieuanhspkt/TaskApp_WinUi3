# TaskApp_WinUI3 — Hướng dẫn Kỹ thuật & Kiến trúc (Dành cho IT/Lập trình viên)

Dự án **TaskApp_WinUI3** là ứng dụng Windows Desktop (WinUI 3 / C# / .NET 8) phục vụ công tác theo dõi tiến độ thẩm định hồ sơ nội bộ cho **Tổ Thẩm định (EVN)**. 

Ứng dụng được thiết kế theo mô hình **phân tán không máy chủ trung tâm (Serverless)**, tự động đồng bộ qua đám mây Microsoft OneDrive và giao tiếp mạng LAN nội bộ giữa các máy trạm.

---

## 1. Sơ đồ Kiến trúc & Luồng Dữ liệu

Ứng dụng được thiết kế theo mô hình **MVVM** (Model-View-ViewModel) kết hợp tầng Dịch vụ (Service Layer):

```
[WinUI 3 UI Page] ──(Binding)──> [ViewModel] 
                                    │
                         [TaskService (Nghiệp vụ)]
                                    │
                           [ApiService (CRUD)]
                                    │
         ┌──────────────────────────┼──────────────────────────┐
         ▼ (Mạng LAN Online)        ▼ (Mạng LAN Offline)       ▼ (Mạng WAN/Cloud)
    [Client Mode]             [Standalone Mode]           [OneDrive Sync]
  Gọi HTTP API tới Host     Đọc/Ghi trực tiếp SQLite      Đồng bộ ngầm dữ liệu
  (Flask transfer_server)   & Ghi kép JSON cục bộ         tự động lên đám mây
```

---

## 2. Giao thức mạng LAN Anchor Protocol (LAP)

Để hoạt động đồng thời 4 người trong mạng LAN mà không cần cài đặt SQL Server trung tâm, App sử dụng giao thức **LAP**:

* **Anchor Node (Máy in IP tĩnh)**: Khi khởi động, các máy trạm sẽ ping địa chỉ `AnchorIp` (được cấu hình trong `config.json`, mặc định timeout 2s) để xác định xem có đang ở trong mạng LAN cơ quan hay không.
  - **Ping FAIL**: Tự động chuyển sang chế độ **Standalone Mode** (đọc/ghi trực tiếp SQLite + JSON cục bộ trên thư mục OneDrive).
  - **Ping OK**: Đọc tệp `leader_registry.json` trên OneDrive để xác định xem có máy nào trong phòng đang làm Host hay chưa.
    * **Chưa có Host**: Tự động làm Host $\rightarrow$ Khởi chạy ngầm Web Server Python (`transfer_server.py`) trên cổng 9876 để nhận các lệnh CRUD từ máy khác.
    * **Đã có Host**: Chuyển sang **Client Mode** $\rightarrow$ Giao tiếp với máy Host thông qua HTTP API.
* **Theo dõi Client (Peer Tracking)**: Mỗi request từ Client gửi lên Host sẽ kèm theo HTTP Header `X-User-Name` và `X-User-IP`. Host sẽ lưu thông tin này để biết ai đang online.
* **Ủy thác khi tắt máy (Designated Successor)**: Khi Host tắt ứng dụng, hệ thống tự động tìm máy Client active gần nhất, ghi đè máy đó làm Host tiếp theo vào `leader_registry.json`, sau đó mới tắt Flask Server.

---

## 3. Quản lý Cơ sở dữ liệu (SQLite & JSON Dual-Write)

Hệ thống lưu trữ sử dụng cơ chế **Ghi kép song song** cực kỳ an toàn:

* **Tệp cơ sở dữ liệu**:
  - `tasks.db` (SQLite): Cơ sở dữ liệu chính để đọc/ghi tốc độ cao.
  - `tasks.json` (JSON): Tệp sao lưu văn bản tĩnh để phục phòng vệ dữ liệu.
* **Cơ chế đóng tệp kết nối (Close-on-Demand)**: Kết nối tới SQLite chỉ mở ra trong vài phần trăm giây để thực thi truy vấn (sử dụng `using var connection`) và đóng lại lập tức. File `.db` không bao giờ bị khóa, giúp OneDrive đồng bộ lên Cloud trơn tru.
* **Tính năng tự phục hồi (Auto-Healing)**: Nếu tệp `tasks.db` bị hỏng cấu trúc vật lý hoặc bị xóa, ứng dụng sẽ tự động đọc dữ liệu từ tệp sao lưu `tasks.json` và tái tạo (Rebuild) lại tệp `.db` hoàn toàn mới chỉ trong 1 giây.
* **Tối ưu ghi song song**: SQLite được thiết lập chế độ ghi nhật ký trước `PRAGMA journal_mode=WAL;` và `PRAGMA synchronous=NORMAL;` để hỗ trợ đa luồng ghi tốt nhất.

---

## 4. Các dịch vụ nền Python (Subprocesses)

Ứng dụng WinUI 3 quản lý hai tiến trình ngầm Python thông qua cơ chế **Windows Job Object** (đảm bảo khi App C# bị kill đột ngột, toàn bộ cây tiến trình Python đi kèm cũng bị dứt điểm hoàn toàn, tránh chiếm dụng cổng):

1. **LAN Transfer Server (`transfer_server.py`)**: 
   - Web Server chạy Flask trên cổng `9876` phục vụ API CRUD hồ sơ và tải tệp tin qua mạng LAN.
2. **Word & Excel Exporter (`Tools/export_report.py`, `Tools/export_weekly_report.py`)**:
   - Sử dụng thư viện `docxtpl` và `xlsxwriter` của Python để điền dữ liệu vào mẫu báo cáo kết quả Mẫu 01D và xuất báo cáo tuần dạng bảng Excel chuyên nghiệp.

---

## 5. Hướng dẫn Phát triển & Biên dịch (Build & Run)

### Yêu cầu hệ thống:
* .NET 8 SDK
* Python 3.10 trở lên (Cài đặt các gói: `pip install flask docxtpl xlsxwriter`)
* Microsoft Visual Studio 2022 ( workloads: .NET Desktop Development & Windows App SDK C# templates)

### Biên dịch qua CLI:
Bắt buộc phải truyền cờ định danh RID (`-r win-x64`) do trình biên dịch XAML của WinUI 3 yêu cầu xác định rõ kiến trúc phần cứng khi chạy độc lập (Self-Contained):

```powershell
# Restore và Build dự án
dotnet build -r win-x64 .\TaskApp_WinUI3.csproj

# Chạy ứng dụng trực tiếp
dotnet run -r win-x64 --project .\TaskApp_WinUI3.csproj

# Publish phiên bản độc lập (không cần cài .NET Runtime trên máy trạm)
dotnet publish -c Release -r win-x64 --self-contained true .\TaskApp_WinUI3.csproj
```

---

## 6. Cấu trúc thư mục dự án

```
TaskApp_WinUI3/
  ├── Assets/                 # Hình ảnh biểu tượng phần mềm
  ├── Helpers/                # Các lớp chuyển đổi màu sắc, SqliteDbHelper, PeerTracker
  ├── Models/                 # Thực thể dữ liệu (TaskItem, LeaderRegistry...)
  ├── Services/               # Lớp Dịch vụ (ApiService, TaskService, GraphApiService...)
  ├── Tools/                  # Các kịch bản python xuất Word, Excel
  ├── Views/                  # Giao diện XAML (TaskListPage, DashboardPage...)
  ├── ViewModels/             # Logic liên kết dữ liệu UI (TaskListViewModel...)
  ├── config.json             # Cấu hình IP Anchor, OneDrive shared URL, danh sách User
  └── transfer_server.py      # Flask LAN Server
```
