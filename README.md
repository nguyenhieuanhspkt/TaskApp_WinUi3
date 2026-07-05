# TaskApp_WinUI3 — Ứng dụng quản lý Thẩm định hồ sơ (EVN)

Ứng dụng Windows Desktop (WinUI 3 / C# / .NET 8) phục vụ quản lý, phân công và theo dõi tiến độ thẩm định hồ sơ nội bộ cho **Tổ Thẩm định (EVN)**. Hoạt động theo mô hình **phân tán không máy chủ trung tâm**, tự động đồng bộ qua Microsoft OneDrive và giao tiếp LAN nội bộ.

## Yêu cầu hệ thống

| Thành phần | Yêu cầu |
|---|---|
| .NET SDK | 8.0 trở lên |
| Python | 3.10+ (kèm Flask: `pip install flask`) |
| Visual Studio | 2022 (workload: .NET Desktop + Windows App SDK) |
| Hệ điều hành | Windows 10 1809+ / Windows 11 |

## Cài đặt & Khởi chạy

```powershell
# Build
dotnet build -r win-x64 .\TaskApp_WinUI3.csproj

# Chạy
dotnet run -r win-x64 --project .\TaskApp_WinUI3.csproj

# Publish (self-contained)
dotnet publish -c Release -r win-x64 --self-contained true .\TaskApp_WinUI3.csproj
```

Hoặc mở `TaskApp_WinUI3.sln` trong VS2022, F5 (Debug x64).

## Cấu trúc thư mục dự án

| Đường dẫn | Mục đích |
|---|---|
| `Models/` | TaskItem, NodeInfo, ActivityModel, OrphanTaskInfo |
| `ViewModels/` | TaskListViewModel, RecentActivityViewModel |
| `Views/` | XAML pages + dialogs (LoginPage, TaskListPage, FileExplorerPage, DashboardPage, SettingsPage...) |
| `Services/` | ApiService, TaskService, LeaderElectionService, GraphApiService, FolderService, LanTransferService, EmailAssignmentService, TaskHealthService, SettingsService |
| `Helpers/` | PeerTracker, LeaderFileService, converters |
| `transfer_server.py` | Flask LAN API server (Python subprocess) |
| `config.json` | Cấu hình người dùng, Anchor IP, EWS, OneDrive paths |

## Các trang chính

1. **LoginPage** — Chọn tài khoản nội bộ, đăng nhập MSAL
2. **TaskListPage** — Danh sách hồ sơ, thanh lọc (trạng thái/năm/tháng/từ khóa), sidebar chi tiết, context menu (mở folder, sửa, xoá, lịch sử, phân quyền, link LAN)
3. **FileExplorerPage** — Duyệt thư mục gói thầu (TreeView + File List), phím tắt Alt+↑/←/→, double-click mở file, auto-refresh sau giải nén
4. **DashboardPage** — Thống kê số lượng hồ sơ theo trạng thái
5. **SettingsPage** — Cấu hình URL OneDrive, Anchor IP, API port, EWS email
6. **OrphanTaskDialog** — Kiểm tra hồ sơ mồ côi, liên kết Recycle Bin

## Cấu hình

- **`config.json`**: `SharedFolderUrl`, `PrivateFolderUrl`, `AnchorIp`, `ApiPort`, `UserPaths`, `UserEmails`, `UserPrivatePaths`, `EwsUrl`, `EwsManagerEmails`, `FolderSuffixes`, `UserColors`
- **`local_settings.json`** (auto-generated): Cài đặt phiên làm việc
- **`scanned_folders.json`** (auto-generated): Cache ánh xạ thư mục OneDrive

## Lịch sử thay đổi

| Ngày | Thay đổi |
|---|---|
| 2026-07-05 | Multi-file Leader Election thay thế single-file registry, xoá split-brain |
| 2026-07-04 | Hợp nhất logic resolve path folder (FileExplorer + OpenFolder) |
| 2026-07-04 | Chuyển cấu hình EWS từ `.env` sang `config.json` |
| 2026-06-30 | Windows Job Object cho Python subprocess (chống orphan process) |
| 2026-06-29 | Resolve Drive ID từ URL OneDrive (Graph API), bỏ Drive ID thủ công |

## Kiến trúc chi tiết

Xem [ARCHITECTURE.md](ARCHITECTURE.md) để biết thông tin về:
- MVVM + Service Layer
- 3 chế độ ApiService (Host / Client / Standalone)
- Giao thức LAN Anchor (LAP) + Multi-file Leader Election
- Data flow (load, create, delete task)
- Quản lý lưu trữ OneDrive & Graph API permissions
- Windows Job Object cho Flask server
- Cơ chế an toàn (atomic write, cache, semaphore, warm-up sync)
