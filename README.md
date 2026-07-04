# TaskApp_WinUI3 — Tài liệu Kiến trúc & Hướng dẫn Kỹ thuật Toàn diện

Dự án **TaskApp_WinUI3** là ứng dụng Windows Desktop hiện đại (WinUI 3 / C# / .NET 8 / Windows App SDK) phục vụ công tác quản lý, phân công và theo dõi tiến độ thẩm định hồ sơ nội bộ cho **Tổ Thẩm định (EVN)**. 

Ứng dụng được thiết kế theo mô hình **phân tán không máy chủ trung tâm (Serverless)**, tự động đồng bộ hóa dữ liệu qua dịch vụ đám mây Microsoft OneDrive và giao tiếp mạng LAN nội bộ giữa các máy trạm một cách thông minh, đảm bảo hoạt động liên tục và an toàn dữ liệu.

---

## 1. Bản đồ Kiến trúc & Các Chế độ Hoạt động

Ứng dụng được xây dựng chặt chẽ theo mô hình **MVVM** (Model-View-ViewModel) kết hợp với tầng Dịch vụ (Service Layer):

```mermaid
graph TD
    UI[WinUI 3 Pages / Views] <-->|Data Binding & Commands| VM[ViewModels]
    VM <-->|Nghiệp vụ / Logic| TS[TaskService]
    TS <-->|Truy cập Dữ liệu| API[ApiService]
    
    API -->|1. Standalone Mode| JSON_Local[Đọc/Ghi trực tiếp JSON cục bộ trên OneDrive]
    API -->|2. Host Mode| Flask_Host[Chạy Flask API Server nội bộ để phục vụ Client]
    API -->|3. Client Mode| HTTP_Client[Gọi HTTP API tới máy Host trong mạng LAN]
    
    Flask_Host -->|Đọc/Ghi dữ liệu| JSON_Local
    JSON_Local <-->|Đồng bộ đám mây tự nhiên| OneDrive[Microsoft OneDrive Cloud]
```

### 3 Chế độ Hoạt động của `ApiService`

| Chế độ | Mô tả | Kích hoạt khi nào |
| :--- | :--- | :--- |
| **Host Mode** | Thiết bị chạy ngầm một Web Server Python Flask (`transfer_server.py`) trên cổng `9877` (hoặc cổng cấu hình). Thực hiện đọc/ghi trực tiếp vào tệp JSON cục bộ trên thư mục OneDrive của mình. Các máy trạm khác (Client) trong LAN sẽ gọi API tới máy này để đồng bộ hóa dữ liệu thời gian thực. | Máy này chiến thắng trong cuộc bầu cử Leader (thường là máy có độ ưu tiên cao nhất đang online). |
| **Client Mode** | Ứng dụng không chạy Web Server local mà gửi toàn bộ yêu cầu CRUD hồ sơ qua giao thức HTTP API tới máy đang đóng vai trò **Host**. Mọi yêu cầu được đính kèm Header định danh `X-User-Name` và `X-User-IP`. | Phát hiện có máy Host khác đang hoạt động trực tuyến trong cùng mạng LAN. |
| **Standalone Mode** | Ứng dụng hoạt động độc lập hoàn toàn. Đọc/ghi trực tiếp các tệp `tasks.json` trên thư mục OneDrive cục bộ của máy trạm. Dữ liệu sẽ tự động đồng bộ hóa lên đám mây thông qua client OneDrive của Windows. | Máy trạm không ở trong mạng LAN cơ quan (không ping được địa chỉ Anchor IP). |

---

## 2. Giao thức LAP & Cơ chế Bầu cử đa tệp (Multi-file Leader Election)

Để phối hợp hoạt động giữa các thành viên trong cùng mạng LAN mà không cần máy chủ trung tâm, ứng dụng sử dụng giao thức **LAN Anchor Protocol (LAP)** với cơ chế **bầu cử đa tệp** (multi-file lease-based election). Cơ chế này thay thế hoàn toàn thiết kế single-file cũ (dùng `leader_registry.json`), giải quyết triệt để vấn đề split-brain (hai Host cùng lúc).

### Kiến trúc lưu trữ

Mỗi máy trạm chỉ ghi **tệp riêng** của mình, không ghi đè tệp của máy khác:

```
{OneDriveRoot}/leader/
  node_hieuna_DESKTOP-7JG01K_001B44.json
  node_chinvn_DESKTOP-ABC123_3C970E.json
  node_hoangbh_LAPTOP-XYZ789_A1B2C3.json
  node_kietnht_PC-001_000000.json
```

Định danh `NodeId` = `{UserName}_{MachineName}_{MacSuffix}` (6 ký tự đầu MAC) — unique tuyệt đối, kể cả khi clone VM hoặc trùng hostname.

### Vòng đời Lease

Mỗi node ghi heartbeat 3-4 giây/lần với `LeaseExpire = now + 10s`:
- **ALIVE**: `now < LeaseExpire`
- **EXPIRED**: `now >= LeaseExpire` — node bị coi là chết, bỏ qua khi bầu cử

### Giải thuật bầu cử Leader

```
Bước 1: Đọc tất cả node_*.json → lọc alive node
Bước 2: Mỗi user chọn 1 node đại diện:
          OrderBy(DevicePriority).ThenBy(Ip).ThenBy(NodeId).First()
Bước 3: Từ danh sách đại diện, chọn Leader toàn cục:
          OrderBy(UserPriority).ThenBy(Ip).ThenBy(NodeId).First()
```

Thứ tự ưu tiên user: `hieuna=1` → `chinvn=2` → `hoangbh=3` → `kietnht=4` → others=99.

### Luồng khởi động

```
InitializeAsync()
├── PingAnchor (timeout 2s) → FAIL → Mode = standalone, return
└── OK:
     ├── WriteSelfNode()          // tạo heartbeat file
     ├── await Task.Delay(500)    // warm-up sync cho OneDrive
     ├── WriteSelfNode()          // refresh LeaseExpire
     ├── LoadAllNodes → ResolveLeader → ApplyMode
     └── StartReconciliationLoop()
```

### Reconciliation Loop (chạy trên ALL nodes — host + client)

```csharp
while (running) {
  WriteSelfNode()                          // heartbeat
  if (counter % 5 == 0) RecheckLan()       // mất LAN → standalone
  LoadAllNodes → ResolveLeader → ApplyMode // tự điều chỉnh
  await Task.Delay(3000-4000 + jitter)
}
```

**Self-demotion**: Nếu node ưu tiên hơn xuất hiện, host tự động demote thành client trong iteration kế tiếp (3-4s).

**Recovery khi API fail**: `ApiService` gọi `_leaderElection.ReconcileNowAsync()` — đọc lại file, resolve leader mới, apply mode ngay lập tức.

### Các cơ chế an toàn

| Cơ chế | Mô tả |
|---|---|
| **Warm-up sync** | Write → 500ms → Write trước khi đọc lần đầu, tránh race OneDrive sync |
| **Atomic write** | Ghi vào `*.tmp` → `File.Move` đè file thật, tránh corrupted file |
| **Cache 200ms** | `LoadAllNodes()` cache 200ms, tránh đọc disk liên tục trong cùng iteration |
| **SemaphoreSlim** | Bảo vệ reconcile khỏi concurrent access giữa loop và `ReconcileNowAsync()` |
| **LAN re-check** | Mỗi 5 iteration re-ping Anchor; nếu mất LAN → MarkShutdown + standalone |
| **Standalone cleanup** | Stop loop + MarkShutdown(LeaseExpire = past) |
| **Bỏ qua file lỗi** | JSON hỏng hoặc file `.tmp` bị bỏ qua, không crash app |
| **Thread-safe** | Mọi truy cập file qua async/await + lock cho cache + semaphore cho reconcile |

### Ưu điểm so với single-file cũ

| Single-file (`leader_registry.json`) | Multi-file (hiện tại) |
|---|---|
| Race condition khi nhiều node ghi cùng file | ✅ Mỗi node ghi file riêng — không race |
| Split-brain cửa sổ 5-15s | ✅ ~0 (deterministic từ tập file) |
| Client không biết leader thay đổi | ✅ Reconciliation loop trên ALL nodes |
| Phụ thuộc OneDrive sync time | ✅ Chỉ cần đọc — không cần ghi đồng thời |
| Successor handoff phức tạp | ✅ Tự động recompute từ alive nodes |

### Live Node Status UI

Click vào chấm tròn trạng thái (🟢) trên thanh công cụ để xem danh sách tất cả node trong LAN:

```
🟢 HOST  (hieuna_DESKTOP-7JG01K_001B44)
▶ hieuna_DESKTOP-7JG01K  (lease 9s)
  chinvn_LAPTOP-8AB23C   (lease 7s)
⚫ kietnht_PC             (expired)
```

- 🟢: Node của mình
- 🔵: Node khác còn alive
- ⚫: Node hết hạn (LeaseExpire)
- Làm mới tự động mỗi 5 giây

---

## 3. Quản lý Lưu trữ Dữ liệu & Chế độ Ngoại tuyến (Offline Mode)

### Cấu trúc Lưu trữ Tệp tin dữ liệu:
* Dữ liệu hồ sơ (Source of Truth) được lưu trữ dưới dạng mảng JSON trong tệp:
  `[Thư mục OneDrive gốc]/Năm {Năm của hồ sơ}/TaskApp/tasks.json`
* Hệ thống đồng thời đọc tệp lịch sử chỉ đọc (Read-only) `tasks_legacy.json` nếu có để hiển thị dữ liệu cũ mà không bao giờ ghi đè lên tệp này, đảm bảo an toàn tuyệt đối cho hồ sơ lưu trữ lịch sử.

### Tự động chuyển đổi Chế độ Ngoại tuyến (Offline Mode):
* Khi mất kết nối tới Backend hoặc Backend của Host gặp sự cố, hệ thống không hiển thị thông báo crash mà tự động chuyển sang chế độ Ngoại tuyến.
* Hệ thống tự động quét tất cả thư mục năm trên OneDrive cục bộ (`Năm 2025`, `Năm 2026`, v.v.), đọc nội dung của các file `tasks.json` tương ứng, gộp chung lại và sắp xếp theo thứ tự Năm giảm dần, sau đó đến ID giảm dần.
* Khi giải tuần tự hóa dữ liệu JSON, bắt buộc cấu hình `NumberHandling = JsonNumberHandling.AllowReadingFromString` trong `JsonSerializerOptions` để tự động xử lý linh hoạt các trường ID hoặc Year lưu dạng chuỗi.

---

## 4. Quản lý Thư mục Hồ sơ & Phân quyền trên OneDrive Cloud (Graph API)

### Phân giải Drive ID từ URL OneDrive:
* Thay vì yêu cầu quản trị viên copy các chuỗi GUID Drive ID phức tạp và dễ nhầm lẫn vào file cấu hình, ứng dụng tích hợp cơ chế tự động phân giải Drive ID thông qua Microsoft Graph API:
  `GET /sites/{host}:/{path}:/drive?$select=id`
* Hệ thống chỉ cần cấu hình 2 đường dẫn URL OneDrive dạng thân thiện trên giao diện:
  - `SharedFolderUrl` (Thư mục dùng chung của Nguyễn Anh Hiếu)
  - `PrivateFolderUrl` (Thư mục chứa hồ sơ Mật của Bùi Huy Hoàng)
* Sau khi phân giải lần đầu, Drive ID được cache lại trong `_driveIdCache` thuộc `GraphApiService` để tối ưu hiệu năng cho các lượt gọi sau.

### Quản lý Phân quyền Hồ sơ Mật (Private Tasks):
* Hồ sơ mật được lưu tại một thư mục chung do người dùng `hoangbh` sở hữu và chia sẻ cho tổ thẩm định.
* Bên trong thư mục chung đó phân chia thành các thư mục con riêng biệt ứng với từng người dùng (ví dụ: `Kiệt`, `Chi`, `Hiếu`...).
* Khi tạo mới một hồ sơ mật, hệ thống sẽ thực hiện phân quyền chặt chẽ trên OneDrive Cloud bằng Graph API: cấp quyền đọc/ghi cho người phụ trách và người sở hữu, thu hồi quyền truy cập (invite/revoke permissions) của các thành viên khác nhằm bảo mật thông tin hồ sơ thẩm định.

---

## 5. Tiến trình truyền tệp LAN (Python Subprocess) & Windows Job Object

Ứng dụng WinUI 3 quản lý dịch vụ truyền tệp LAN Flask server thông qua tiến trình chạy ngầm Python (`transfer_server.py`) hoạt động trên cổng `9877`.

### Cơ chế chống rò rỉ tiến trình bằng Windows Job Object:
Để tránh tình trạng cổng `9877` bị chiếm dụng khi ứng dụng WinUI 3 bị kết thúc đột ngột (crash hoặc bị kill qua Task Manager) khiến Flask server trở thành tiến trình mồ côi (zombie/orphan process), ứng dụng áp dụng cơ chế Windows Job Object thông qua P/Invoke:
1. Gọi API Windows: `CreateJobObject`, `SetInformationJobObject`, `AssignProcessToJobObject`.
2. Thiết lập cờ hiệu `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` cho Job Object.
3. Gán tiến trình Python (`_serverProcess`) vào Job Object này.
4. Khi ứng dụng C# kết thúc hoặc crash, hệ điều hành tự động đóng handle của Job Object, lập tức dứt điểm (kill) toàn bộ cây tiến trình Python đi kèm một cách triệt để.

---

## 6. Các Phân hệ và Trang Giao diện Chính

Ứng dụng sở hữu bộ giao diện Fluent Design cao cấp, trực quan và tích hợp nhiều công cụ hỗ trợ công việc thẩm định:

1. **LoginPage (`Views/LoginPage.xaml`)**: 
   - Hỗ trợ lựa chọn tài khoản nội bộ nhanh chóng.
   - Tích hợp đăng nhập tài khoản Microsoft cá nhân hoặc cơ quan qua thư viện MSAL phục vụ xác thực Graph API.
2. **TaskListPage (`Views/TaskListPage.xaml`)**:
   - Giao diện quản lý chính chứa danh sách các hồ sơ thẩm định.
   - Thanh công cụ lọc dữ liệu đa năng: Lọc theo trạng thái hồ sơ (Đang làm/Đã gửi/Hoàn thành), lọc theo Năm, Tháng và ô tìm kiếm từ khóa thông minh.
   - Sidebar chi tiết hiển thị toàn bộ thuộc tính của hồ sơ được chọn mà không cần mở trang mới.
   - Menu chuột phải (Context Menu) hỗ trợ đầy đủ các thao tác: Mở thư mục local nhanh, chỉnh sửa thông tin (chỉ cho phép sửa Tiêu đề/Nhóm/Hạn nộp và bảo toàn các trường ngày bắt đầu/kết thúc), Xóa mềm hồ sơ (thư mục cục bộ được đổi tên thành đuôi `_đã xóa` để tránh mất mát dữ liệu), Xem lịch sử hồ sơ, Quản lý phân quyền OneDrive, Lấy link truyền tệp LAN qua Clipboard.
3. **FileExplorerPage (`Views/FileExplorerPage.xaml`)**:
   - Trình duyệt tệp tin thu nhỏ được tích hợp trực tiếp trong ứng dụng.
   - Hiển thị cấu trúc thư mục của gói thầu thông qua TreeView động ở bên trái và danh sách tệp tin (File List View) ở bên phải.
   - Hỗ trợ các phím tắt điều hướng nhanh như Windows Explorer thực tế: `Alt + Up` để về thư mục cha, `Alt + Left`/`Right` để điều hướng Back/Forward trong lịch sử xem thư mục.
   - Cho phép double-click mở tệp bằng chương trình mặc định của Windows, tự động làm mới danh sách sau khi giải nén tệp Zip.
4. **DashboardPage (`Views/DashboardPage.xaml`)**:
   - Phân tích số liệu và thống kê số lượng hồ sơ theo từng trạng thái (Đang xử lý, Đã gửi báo cáo, Đã hoàn tất).
   - Biểu đồ và chỉ số hiệu suất trực quan giúp lãnh đạo và thành viên nắm bắt nhanh khối lượng công việc.
5. **SettingsPage (`Views/SettingsPage.xaml`)**:
   - Cung cấp giao diện cấu hình dành cho Admin và User: Nhập URL thư mục chia sẻ OneDrive, IP máy in Anchor, cổng API LAN.
   - Kiểm tra kết nối EWS (Exchange Web Services) với email Exchange nội bộ: email tự động từ tên đăng nhập (`{user}@vinhtan4tpp.evn.vn`), URL mặc định `https://vinhtan4tpp.evn.vn/EWS/Exchange.asmx`, có thể chọn thư mục con của Inbox để lọc email giao việc. Toàn bộ cấu hình EWS lưu trong `config.json`.
   - Cho phép kiểm tra trạng thái kết nối tới dịch vụ đám mây và mạng LAN trực tiếp.
6. **Task Health & Orphan Task Dialog (`Views/OrphanTaskDialog.xaml`)**:
   - Quét sự không đồng nhất giữa danh sách hồ sơ trên database JSON và các thư mục vật lý thực tế trên OneDrive local.
   - Phát hiện các thư mục không có hồ sơ liên kết (thư mục mồ côi) hoặc hồ sơ bị mất thư mục vật lý, đưa ra liên kết truy cập nhanh vào Thùng rác OneDrive (Recycle Bin) để khôi phục.

---

## 7. Cấu trúc Thư mục Nguồn của Dự án

```
TaskApp_WinUI3/
  ├── .agents/                # Tệp quy tắc cấu hình và hướng dẫn phát triển của AI Agent
  ├── Assets/                 # Hình ảnh, biểu tượng và tài nguyên đồ họa của ứng dụng
  ├── Helpers/                # Các bộ chuyển đổi (Converters) và lớp hỗ trợ kỹ thuật (PeerTracker, CategoryColor, LeaderFileService...)
  ├── Models/                 # Thực thể dữ liệu chính (TaskItem, NodeInfo, ActivityModel, OrphanTaskInfo...)
  ├── Services/               # Các dịch vụ nghiệp vụ (Core Services):
  │     ├── ApiService.cs            - Điều phối CRUD dữ liệu theo 3 chế độ (Host/Client/Standalone)
  │     ├── TaskService.cs           - Xử lý nghiệp vụ chính, lọc hồ sơ, phân quyền Graph API
  │     ├── LeaderElectionService.cs - Ping Anchor IP, multi-file leader election, reconciliation loop, live node status
  │     ├── LanTransferService.cs    - Khởi chạy và quản lý vòng đời Flask Server qua Windows Job Object
  │     ├── GraphApiService.cs       - Giao tiếp MSAL, phân giải Drive ID từ URL OneDrive và phân quyền Cloud
  │     ├── FolderService.cs         - Xác định đường dẫn cục bộ (hợp nhất logic path cho cả FileExplorerPage và OpenFolder), điều khiển Explorer.exe mở thư mục
  │     ├── EmailAssignmentService.cs - Kết nối EWS (Exchange Web Services), quét email giao việc từ tổ trưởng, tự động phát hiện phân công mới
  │     ├── TaskHealthService.cs     - Kiểm tra và phát hiện hồ sơ mồ côi hoặc thiếu thư mục vật lý
  │     └── SettingsService.cs       - Lưu trữ và đồng bộ hóa cấu hình người dùng cục bộ
  ├── ViewModels/             # Các lớp liên kết dữ liệu giao diện (TaskListViewModel, RecentActivityViewModel)
  ├── Views/                  # Giao diện XAML và Code-Behind (.xaml.cs) cho các trang và hộp thoại
  ├── transfer_server.py      # Flask LAN API Server phục vụ truyền file và API CRUD từ máy trạm Client
  ├── config.json             # File cấu hình phân hệ người dùng, IP Anchor, email, đường dẫn gốc OneDrive, và cấu hình EWS (EwsUrl, EwsManagerEmails, EwsPass, EwsFolder)
  └── TaskApp_WinUI3.csproj   # File cấu hình dự án .NET 8 WinUI 3
```

---

## 8. Hướng dẫn Phát triển & Biên dịch ứng dụng (Build & Run)

### Yêu cầu Môi trường:
* **.NET 8 SDK**
* **Python 3.10 trở lên** (Cài đặt các gói phụ thuộc cho Flask server: `pip install flask`)
* **Microsoft Visual Studio 2022** (Đã cài đặt khối lượng công việc: *.NET Desktop Development* & *Windows App SDK C# templates*)

### Biên dịch và Khởi chạy qua dotnet CLI:
Do cơ chế biên dịch XAML của WinUI 3 yêu cầu xác định rõ kiến trúc phần cứng khi xây dựng ứng dụng độc lập (Self-Contained), bạn **bắt buộc** phải truyền cờ định danh nền tảng `-r win-x64`:

```powershell
# 1. Khôi phục gói tin và biên dịch dự án
dotnet build -r win-x64 .\TaskApp_WinUI3.csproj

# 2. Khởi chạy ứng dụng trực tiếp từ CLI
dotnet run -r win-x64 --project .\TaskApp_WinUI3.csproj

# 3. Đóng gói và phát hành phiên bản độc lập (Self-Contained - không cần cài đặt .NET Runtime trên máy trạm)
dotnet publish -c Release -r win-x64 --self-contained true .\TaskApp_WinUI3.csproj
```

### Triển khai ứng dụng:
* Dự án hỗ trợ cả 2 chế độ đóng gói thông qua các file kịch bản có sẵn ở thư mục gốc:
  - `deploy_packaged.bat`: Đóng gói ứng dụng dưới dạng gói MSIX bảo mật.
  - `deploy_unpackaged.bat`: Triển khai ứng dụng chạy trực tiếp không cần đóng gói MSIX (thích hợp cho thử nghiệm nhanh).

---

## 9. Lịch sử thay đổi quan trọng

### 2026-07-04 — Hợp nhất logic resolve path folder (FileExplorerPage + OpenFolder)

**Vấn đề:** Double-click vào folder trong FileExplorerPage dùng logic path khác với nút "Mở thư mục OneDrive" trên TaskItem, dẫn đến private task không tìm thấy thư mục.

**Giải pháp:**
- Thêm `FolderService.ResolveFolderPath(TaskItem)` chứa logic resolve path chung: PrivateRootPath → CalculatedLocalPath → SettingsService.GetCalculatedPath → OneDrive fallback.
- `FileExplorerPage.ResolveAndBuildTree()` gọi `FolderService.ResolveFolderPath()` thay vì tự triển khai.
- `FolderService.OpenOneDriveFolder()` cũng dùng lại method này.

**File thay đổi:** `Services/FolderService.cs`, `Views/FileExplorerPage.xaml.cs`

### 2026-07-04 — Chuyển cấu hình EWS từ `.env` sang `config.json`

**Vấn đề:** Cấu hình EWS (Exchange Web Services) lưu trong file `.env` riêng, không đồng nhất với các settings khác dùng `ConfigLoader`.

**Giải pháp:**
- Thêm 4 properties vào `ConfigLoader` (`EwsUrl`, `EwsManagerEmails`, `EwsPass`, `EwsFolder`) — load/save từ `config.json`.
- `SettingsPage.LoadEwsSettings()` đọc từ `ConfigLoader`; `SaveEwsSettings()` ghi vào `ConfigLoader` + `SaveConfig()`.
- `EmailAssignmentService` đọc EWS config từ `ConfigLoader` thay vì `EnvLoader.Load(EnvPath)`.
- Email EWS tự động sinh từ công thức `{CurrentUser}@vinhtan4tpp.evn.vn`.
- Xoá `Services/EnvLoader.cs`.

**File thay đổi:** `ConfigLoader.cs`, `config.json`, `Views/SettingsPage.xaml.cs`, `Services/EmailAssignmentService.cs`

### 2026-07-05 — Multi-file Leader Election thay thế single-file registry

**Vấn đề:** Single-file `leader_registry.json` gây split-brain (2 host cùng lúc) do race condition khi nhiều node ghi cùng file qua OneDrive.

**Giải pháp:**
- Mỗi node ghi tệp riêng `leader/node_{NodeId}.json` — không race, không split-brain.
- NodeId = `{UserName}_{MachineName}_{MacSuffix}` (6 ký tự MAC) — unique tuyệt đối.
- Lease-based heartbeat (LeaseExpire = now + 10s), mỗi node update file riêng mỗi 3-4s.
- Leader được tính deterministic từ tập file: theo user priority → IP → NodeId.
- Reconciliation loop chạy trên ALL nodes (host + client), không chỉ host.
- `ReconcileNowAsync()` gọi khi HTTP API fail, trigger re-election ngay lập tức.
- Self-demotion: nếu node ưu tiên hơn xuất hiện, host tự động demote thành client.
- Warm-up sync (Write → 500ms → Write) tránh race OneDrive sync lần đầu.
- Live Node Status UI (Flyout trên status dot) hiển thị tất cả node + lease seconds.
- Xoá `LeaderRegistry.cs` (không còn dùng), xoá `PeerTracker` successor logic.

**File thay đổi:**
| File | Action |
|---|---|
| `Models/NodeInfo.cs` | **Mới** — model per-node với lease/priority |
| `Helpers/LeaderFileService.cs` | **Mới** — atomic write, cache 200ms, load/filter alive |
| `Services/LeaderElectionService.cs` | **Rewrite** — multi-file election + reconciliation loop |
| `Views/TaskListPage.xaml` | **Sửa** — NodeStatusFlyout trên status dot |
| `Views/TaskListPage.xaml.cs` | **Sửa** — ModeChanged hook + UpdateNodeStatusUI timer |
| `Services/ApiService.cs` | **Sửa** — ReconcileNowAsync() trên HTTP fail |
| `ConfigLoader.cs` | **Sửa** — +GetMacHash() cho NodeId |
| `Models/LeaderRegistry.cs` | **Xoá** |

