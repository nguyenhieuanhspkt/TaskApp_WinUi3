# AGENTS.md — TaskApp_WinUI3 (EVN Thẩm định)

## Architecture

**MVVM** (Model-View-ViewModel) with Service layer. C# / .NET 8 / WinUI 3.

```
App.xaml.cs → MainWindow → Frame navigation
  ├── LoginPage        — user selection, MSAL login, OneDrive Cloud sync
  ├── TaskListPage     — main task list + sidebar + context menu
  │   └── TaskListViewModel — data binding, filter, commands
  │       ├── TaskService          — business logic (port from PyQt5 TaskPresenter)
  │       ├── ApiService           — CRUD JSON (3 modes: Host/Client/Standalone)
  │       ├── LeaderElectionService — Anchor ping, election, successor, shutdown
  │       ├── PeerTracker          — Active clients tracking từ X-User-Name header
  │       ├── GraphApiService      — MSAL + Microsoft Graph API
  │       └── LanTransferService   — Flask LAN file transfer server
  ├── SettingsPage     — admin/user config
  └── DashboardPage    — statistics
```

---

## LAN Anchor Protocol (LAP)

### Kiến trúc tổng thể

Mỗi máy trạm khi khởi động ping máy in (Anchor Node - IP tĩnh) để xác định chung LAN.

- **OK** → chế độ Host/Client thay phiên (Designated Successor)
- **FAIL** → chế độ Standalone: đọc/ghi JSON trực tiếp (code cũ), đồng bộ qua OneDrive

### Cơ chế hoạt động

```
App khởi động:
  1. Ping AnchorIp (async, timeout 2s)
  2. FAIL → Standalone mode (code JSON cũ)
  3. OK:
     a. Test DB connection (Neon PostgreSQL)
     b. DB fail → Standalone mode
     c. DB OK → INSERT heartbeat (lease 95 phút)
     d. Query alive nodes → có host active → HTTP ping → OK → Client mode
     e. Không có host → tự Host → start Flask API
     f. Host renewal heartbeat mỗi 90 phút
     g. Client reconcile mỗi 30s (SELECT + sticky guard)
```

### Host tracking & successor

- Mỗi API request từ client gửi header `X-User-Name` + `X-User-IP`
- Host cập nhật active_clients (last_seen timestamp)
- Khi shutdown: chọn user active gần nhất → ghi next_host → shutdown
- Không health check, không heartbeat riêng

### 3 chế độ ApiService

| Mode | Mô tả | Khi nào |
|---|---|---|
| **Host** | Flask API server chạy local. Đọc/ghi JSON trực tiếp (code gốc). Các client gọi tới. | Máy này là host đương nhiệm |
| **Client** | Gọi HTTP tới API host để CRUD task. Gửi kèm X-User-Name header. | Có host online trong LAN |
| **Standalone** | Đọc/ghi JSON trực tiếp (giống code cũ). | Không chung LAN (anchor fail) |

### File coordination

| File | Vai trò | Nơi lưu |
|---|---|---|
| `leader_nodes` table | Host tracking, successor, lease, election | Neon PostgreSQL |
| `Năm {y}/TaskApp/tasks.json` | Task data (source of truth) | OneDrive |
| `Năm {y}/TaskApp/tasks_legacy.json` | Task history (read-only) | OneDrive |

### Thứ tự failover

```
Host crash → Client detect API fail → retry → fail → đọc registry
  ├── Registry "shutdown" + next_host → thử API successor
  │   ├── OK → tiếp tục Client
  │   └── Fail → tự Host
  └── Registry "active" (chưa kịp update) → retry → fail → tự Host
```

### Thứ tự failover (Neon SQL)

```
Host crash → Client detect API fail → retry → fail → reconcile DB
  ├── Lease còn hạn (host còn trong leader_nodes active) → retry tiếp
  └── Lease hết hạn (95 phút sau crash) → client tự promote → INSERT/UPDATE leader_nodes
```

## Entrypoint

- **App**: `dotnet run -r win-x64 --project .\TaskApp_WinUI3.csproj`
- Or from VS: open `TaskApp_WinUI3.sln`, F5 (Debug x64)
- **Build**: `dotnet build -r win-x64 .\TaskApp_WinUI3.csproj`

## Key files (port from PyQt5 TaskApp)

| File | Purpose | Status |
|---|---|---|
| `Models/TaskItem.cs` | Task entity (JSON-serializable) | ✅ Enhanced with `Content`, `CreatedAt`, `EditedAt`, `IsPrivate`, `SharedWith`, `FromDict()` |
| `Services/ApiService.cs` | CRUD tasks.json + folder ops + caching | ✅ Added `GetMaxPhysicalId`, `ClaimDeletedFolder`, `MarkFolderDeleted`, `CreateTaskFolder`, caching |
| `Services/TaskService.cs` | Business logic (filter, permissions, CRUD, Graph API restrict) | ✅ NEW — port from PyQt5 `TaskPresenter` |
| `Services/LanTransferService.cs` | Start/stop Flask transfer server | ✅ NEW |
| `Services/GraphApiService.cs` | MSAL + Microsoft Graph API calls | ✅ Existing |
| `Services/SettingsService.cs` | Admin/User settings persistence | ✅ Existing |
| `ViewModels/TaskListViewModel.cs` | Data binding, filter, auto-refresh | ✅ Updated with `TaskService`, `IsAdmin`, month/year filter, 200s timer |
| `Views/DashboardPage.xaml(.cs)` | Statistics dashboard | ✅ NEW |
| `Views/PermissionEditorDialog.xaml(.cs)` | OneDrive permission management | ✅ NEW |
| `Views/TaskHistoryDialog.xaml(.cs)` | Task history viewer | ✅ NEW |
| `Views/FinalReviewDialog.xaml(.cs)` | Final review form (status → done) | ✅ NEW |
| `Views/TransferLinkDialog.xaml(.cs)` | LAN transfer link + copy clipboard | ✅ NEW |
| `transfer_server.py` | Flask file upload server + API CRUD + client tracking | ✅ Added `__main__` entry point (env vars), routes `/api/*` |
| `Services/LeaderElectionService.cs` | Anchor ping, election, successor, shutdown, Neon SQL election | ✅ Sửa — inject IDatabaseService, host heartbeat 90 phút |
| `Helpers/PeerTracker.cs` | Active clients tracking từ X-User-Name header | ✅ NEW |
| `Models/LeaderRegistry.cs` | Leader registry model (legacy, replaced by Neon) | ✅ NEW |
| `Helpers/CredentialHelper.cs` | Windows Credential Manager CRUD cho DB connection | ✅ NEW |
| `Helpers/ConnectionStringHelper.cs` | URI normalize, pooler detect, pooling policy | ✅ NEW |
| `Services/IDatabaseService.cs` | Generic DB interface | ✅ NEW |
| `Services/DatabaseService.cs` | NpgsqlDataSource singleton + retry + observable | ✅ NEW |
| `Services/LeaderDbService.cs` | Leader election DB ops (heartbeat, renew, query, shutdown) | ✅ Sửa — inject IDatabaseService, lease 5700s |

## Features implemented

- **Task CRUD**: create (with folder + auto ID + restrict permissions), update, soft delete (rename to `_đã xóa`)
- **Filter**: by status (doing/sent/done), month, year, search query
- **Permissions**: `IsAdmin` from `shared_folder_config.json`, `CanModify`, `CanAccessFolder`, owner mapping (Chinvn→admins, Kietnht→tuank, etc.)
- **Graph API**: MSAL login, OneDrive folder ops, invite/revoke permissions
- **Auto-refresh**: 200s timer reloads task list
- **LAN file transfer**: Flask server on port 9876
- **LAN Anchor Protocol**: Anchor ping, designatied successor, 3 modes (Host/Client/Standalone)
- **Client tracking**: Active clients từ X-User-Name header, no heartbeat
- **OneDrive backup**: JSON files sync tự nhiên qua OneDrive
- **Dashboard**: task count by status
- **Final review**: form before marking done
- **Transfer link**: build LAN URL, copy to clipboard

## Features excluded (not ported from PyQt5)

- ❌ Email (Exchange EWS, SMTP)
- ❌ Firebase
- ❌ File export (Word/Excel/PDF)
- ❌ OCR
- ❌ AI Hub (Gemini, OpenRouter, Qwen, Ollama)
- ❌ BaoCaoThamDinh (Flask web app)
- ❌ Search (Meilisearch, search_item2)
- ❌ TSKT (vật tư audit)

## Data flow

### Load tasks
```
TaskListPage.OnNavigatedTo → ViewModel.Initialize()
  → ViewModel.StartAutoRefresh(200s)
  → ViewModel.LoadTasksAsync()
    → ApiService.GetTasksAsync() (with 30s cache)
      → Host: reads tasks.json + tasks_legacy.json from OneDrive local
      → Client: GET /api/tasks from host
      → Standalone: reads tasks.json directly
    → ApplyFilter + UpdateTaskPaths
```

### Create task
```
TaskListPage → NewTaskForm dialog
  → ViewModel.TaskService.CreateTaskAsync
    → ClaimDeletedFolder or GetMaxPhysicalId + CreateTaskFolder
    → ApiService.CreateTaskAsync (save JSON)
      → Host: writes JSON directly
      → Client: POST /api/tasks → host writes JSON
      → Standalone: writes JSON directly
    → TaskService.RestrictFolderPermissionsAsync (Graph API)
```

### Delete task
```
Context menu → ViewModel.DeleteTaskAsync
  → TaskService.DeleteTaskAsync
    → ApiService.MarkFolderDeleted (local folder → _đã xóa)
    → ApiService.DeleteTaskAsync (remove from JSON)
      → Host: writes JSON directly
      → Client: DELETE /api/tasks/:id/:year → host writes JSON
      → Standalone: writes JSON directly
```

## Lịch sử thay đổi quan trọng

### 2026-06-29 — Resolve Drive ID từ URL (Graph API), bỏ Drive ID thủ công

**Vấn đề:** Drive ID là GUID khó copy, user thường không biết cách lấy.

**Giải pháp:**
- Dùng `GET /sites/{host}:/{path}:/drive?$select=id` để resolve Drive ID từ URL
- Chỉ cần copy URL từ browser (dễ, ai cũng làm được)
- Cache `_driveIdCache` trong `GraphApiService` (tránh gọi lại mỗi lần)
- Settings chỉ còn 2 URL: `SharedFolderUrl` (Hiếu) + `PrivateFolderUrl` (Hoàng)
- Drive ID không còn trong config, không còn Settings UI

**File thay đổi:**
| File | Thay đổi |
|------|----------|
| `ConfigLoader.cs` | Thêm `PrivateFolderUrl`, bỏ `UserPrivateDriveIds`, `UserPrivateRootFolderIds` |
| `config.json` | Thay 2 dict cũ = `PrivateFolderUrl` |
| `GraphApiService.cs` | `ResolveDriveIdFromUrlAsync()` + `GetDriveIdAsync(isPrivate)` + cache |
| `SettingsPage.xaml` | Chỉ còn FolderUrl + PrivateFolderUrl, bỏ Drive ID/per-user ItemsControl |
| `SettingsPage.xaml.cs` | Đơn giản hoá load/save, bỏ `PrivateConfigItem` |

**Kiến trúc mới:**
- Normal task → `ResolveDriveIdFromUrlAsync(ConfigLoader.SharedFolderUrl)`
- Private task → `ResolveDriveIdFromUrlAsync(ConfigLoader.PrivateFolderUrl)`
- Cache theo URL → 1 lần gọi Graph API cho mỗi URL

**Kiến trúc private folder:**
- Hoàng tạo 1 folder chung trong OneDrive của Hoàng
- Bên trong có cấu trúc: `Tệp của Bùi Huy Hoàng - Tổ Thẩm định/Năm {year}/{privateName}/{taskFolder}`
- Mỗi user (Kiệt, Chi, Hiếu) có 1 folder riêng (`kietnht`, `Chinvn`, `Hiếu`) trong folder chung đó
- `UserPrivatePaths` trong config.json map username → path prefix (VD: `"Kietnht": "Tệp của Bùi Huy Hoàng - Tổ Thẩm định"`)
- Graph path: `{UserPrivatePath}/Năm {year}/{privateName}/{taskFolder}`

**Cách dùng:**
1. Hiếu copy URL OneDrive của mình dán vào ô "URL OneDrive chia sẻ (của Hiếu)" — chỉ cần 1 lần
2. Hoàng copy URL OneDrive của mình (folder chung) dán vào ô "URL OneDrive chia sẻ (của Hoàng)" — chỉ cần 1 lần
3. App tự resolve Drive ID từ URL khi cần (cache theo URL)

### 2026-06-29 — Fix LAN Transfer: Flask health-check + python fallback

**Vấn đề:** `ModuleNotFoundError: No module named 'flask'` + không health-check + hardcode năm.

**Giải pháp:**
- `pip install flask` (cài thủ công)
- `LanTransferService.cs`: thêm health-check poll 5s, fallback `python`/`python3`/`py`, thêm `TRANSFER_YEAR` env
- `transfer_server.py`: bỏ hardcode `CURRENT_YEAR = 2026`, tự động lấy năm hiện tại
- `TaskListPage.xaml.cs`: `OnNavigatedFrom` gọi `_lanService.Stop()` dứt process Python

### 2026-06-30 — Quản lý vòng đời tiến trình Python LAN Server qua Windows Job Object

**Vấn đề:** Tránh rò rỉ tiến trình chạy ngầm (zombie/orphan process) của Flask API (`transfer_server.py`) khi ứng dụng WinUI 3 kết thúc đột ngột (crash hoặc bị kill qua Task Manager) khiến cổng 9876 bị chiếm dụng.

**Giải pháp:**
- Sử dụng cơ chế Windows Job Object (thông qua P/Invoke gọi các hàm API Windows: `CreateJobObject`, `SetInformationJobObject`, `AssignProcessToJobObject`).
- Thiết lập flag `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` cho Job Object và gán tiến trình Python (`_serverProcess`) vào Job này.
- Khi ứng dụng C# kết thúc hoặc crash, hệ điều hành tự động đóng handle của Job Object, từ đó tự động dứt điểm (kill) toàn bộ cây tiến trình Python đi kèm mà không cần dựa vào logic tắt thủ công.

### 2026-07-06 — PDF file picker mở từ thư mục làm việc của hồ sơ

**Vấn đề:** `SavePdfToVaultAsync` dùng `FileOpenPicker` không cho chỉ định thư mục mặc định → mỗi lần lưu PDF phải điều hướng thủ công đến thư mục hồ sơ.

**Giải pháp:**
- `PickFileAsync` nhận thêm tham số `initialFolderPath` (optional string)
- Khi có `initialFolderPath`: dùng native Win32 `GetOpenFileNameW` (P/Invoke, không cần dependency ngoài) với `InitialDirectory` = task path
- Khi không có `initialFolderPath`: dùng `FileOpenPicker` như cũ
- `TaskListCoordinator.SavePdfToVaultAsync` truyền `taskPath` vào `PickFileAsync`

**File thay đổi:**
| File | Thay đổi |
|------|----------|
| `DialogService.cs` | `PickFileAsync` signature: thêm `string? initialFolderPath = null`; thêm `OpenFileNameDialog` + `OpenFileName` struct + P/Invoke `GetOpenFileNameW`; thêm `using System.Runtime.InteropServices; using System.IO;` |
| `TaskListCoordinator.cs:358` | `PickFileAsync(".pdf")` → `PickFileAsync(".pdf", taskPath)` |

### 2026-07-06 — Neon PostgreSQL leader election + Credential Manager + tối ưu heartbeat 90 phút

**Vấn đề:** OneDrive file-based leader election (`leader_registry.json`) gây race condition dual host do sync không kịp thời.

**Giải pháp:**
- Thay `leader_registry.json` bằng bảng `leader_nodes` trên Neon PostgreSQL
- Connection string lưu trong Windows Credential Manager (`PasswordVault`), không phải `config.json`
- `DatabaseService` singleton (`NpgsqlDataSource`) inject qua DI
- Thêm `ConnectionStringHelper` tự động normalize URI→KV, strip `channel_binding`, auto-detect pooler endpoint
- Thêm DB config card trong **User tab** Settings (PasswordBox + Save/Test/Clear)

**Tối ưu Neon Free Tier (100 compute hours/tháng):**
- **Chỉ Host heartbeat** mỗi 90 phút (`RenewLeaseAsync`) — client không bao giờ ghi DB
- **Lease_expire = 95 phút** — nếu host crash, DB tự expire lease sau 95 phút mới cho client promote
- **Client dùng HTTP ping** (Flask API LAN, port 9877) để phát hiện host alive
- **Reconcile** (SELECT + sticky guard) mỗi 30s — chỉ đọc, không tốn compute
- Tổng compute: **~1.7h/ngày → ~51h/tháng ✅ trong 100h Free**

**File thay đổi:**
| File | Thay đổi |
|------|----------|
| `Helpers/CredentialHelper.cs` | Mới — PasswordVault CRUD |
| `Helpers/ConnectionStringHelper.cs` | Mới — URI normalize, pooler detect, pooling policy |
| `Services/IDatabaseService.cs` | Mới — generic DB interface |
| `Services/DatabaseService.cs` | Mới — NpgsqlDataSource singleton + retry + observable |
| `Services/LeaderDbService.cs` | Sửa — inject IDatabaseService, thêm RenewLeaseAsync, lease 5700s |
| `Services/LeaderElectionService.cs` | Sửa — inject IDatabaseService, loop 3 timer (90 phút / 30s / 2 phút) |
| `App.xaml.cs` | Sửa — DI registration IDatabaseService |
| `Views/SettingsPage.xaml` + `.cs` | Sửa — DB config card trong User tab |
| `TaskApp_WinUI3.csproj` | Sửa — thêm Npgsql, GenerateAssemblyInfo=false |

### 2026-07-06 — Fix config.json không tìm thấy khi F5 từ VS + xoá TestDbConnection

**Vấn đề:** VS Debug x64 build ra `bin\x64\...` khác CLI build `bin\...` → `config.json` không copy đến output → `ConfigLoader.Initialize()` không tìm thấy → `_cachedPaths` rỗng → lỗi "Không tìm thấy thư mục làm việc hợp lệ".

**Giải pháp:**
- `ConfigLoader.Initialize()`: thêm walk-up 5 cấp parent directory từ `BaseDirectory` → tìm được `config.json` ở project root dù build từ VS hay CLI
- `Tools\TestDbConnection\` bị xoá vì SDK project auto-glob gây xung đột entry point (TestDbConnection top-level statements thành entry point thay vì WinUI)

**File thay đổi:**
| File | Thay đổi |
|------|----------|
| `ConfigLoader.cs` | Thêm walk-up tìm config.json khi không thấy ở BaseDirectory |
| `Views/SettingsPage.xaml` + `.cs` | Thêm status dot (🟢/🔴) cho DB config card |
| `TaskApp_WinUI3.csproj` | Xoá `<Compile Remove>` không còn cần (TestDbConnection đã xoá) |

### 2026-07-06 — Tích hợp MongoDB, fix tương thích TLS SChannel (0x80090326), sửa lỗi đóng gói thiếu config.json

**Vấn đề:**
1. Lỗi map BSON khi tải node từ MongoDB Atlas: `MongoNodeDoc` thiếu `[BsonIgnoreExtraElements]` dẫn đến quăng ngoại lệ `FormatException` do trường `_id` ẩn của MongoDB.
2. Lỗi bắt tay bảo mật TLS `0x80090326` (SEC_E_ILLEGAL_MESSAGE) trên một số máy trạm/máy laptop chạy Windows do tường lửa kiểm duyệt giải mã SSL của cơ quan (SSL Inspection) hoặc do tương thích TLS 1.3 của Windows SChannel.
3. Khi đóng gói bản Unpackaged (`deploy_unpackaged.bat`), file `config.json` bị loại khỏi build output dẫn đến lỗi không tìm thấy thư mục làm việc khi đem sang máy trạm khác (nơi không có cấu trúc code gốc).
4. Quy trình đóng gói trên các máy không cài Python/PyInstaller (như laptop của user) bị báo lỗi biên dịch file `transfer_server.exe`.

**Giải pháp:**
- Thêm `[BsonIgnoreExtraElements]` vào lớp mô hình `MongoNodeDoc` của `MongoLeaderService`.
- Cấu hình `MongoClientSettings.SslSettings` ép buộc chạy giao thức **TLS 1.2** và bỏ qua xác thực chứng chỉ (`ServerCertificateValidationCallback = true`) để chống tường lửa giải mã SSL nội bộ của EVN.
- Đổi từ `<None Remove="config.json" />` sang `<None Update="config.json"><CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory></None>` trong file `.csproj` để tự động copy file cấu hình sang thư mục `Publish`.
- Bổ sung kiểm tra tệp tin có sẵn trong `deploy_unpackaged.bat`, bỏ qua chạy PyInstaller nếu tìm thấy file biên dịch sẵn `Tools/transfer_server.exe`, đồng thời thực hiện đưa file chạy này lên git quản lý.

**File thay đổi:**
| File | Thay đổi |
|------|----------|
| `Services/MongoLeaderService.cs` | Thêm attribute `[BsonIgnoreExtraElements]`, import namespace, ép cấu hình `SslSettings` (TLS 1.2, bypass cert) |
| `TaskApp_WinUI3.csproj` | Cấu hình copy `config.json` sang output directory khi build/publish |
| `deploy_unpackaged.bat` | Kiểm tra sự tồn tại của `Tools/transfer_server.exe` để bỏ qua bước chạy PyInstaller |
| `Tools/transfer_server.exe` | Đẩy file biên dịch sẵn lên Git (force track) |

### 2026-07-06 — Tối ưu hóa tốc độ chuyển đổi Host (Failover Speed) và sửa lỗi Python HTTP 500

**Vấn đề:**
1. Lỗi Python Flask Server trả về HTTP 500 khi Client gọi `GET /api/tasks` do dữ liệu `id` hoặc `year` trong file `tasks.json` lưu dưới dạng chuỗi (`str`), gây lỗi khi sắp xếp danh sách bằng toán tử âm (unary -).
2. Thời gian đổi Host khi Desktop tắt máy chủ động bị lâu (do loop reconcile mặc định là 30 giây) và UI không tự động cập nhật danh sách hồ sơ khi trạng thái Host/Client thay đổi.

**Giải pháp:**
- Thêm hàm `safe_int()` và chuẩn hóa trường `id`, `year` thành kiểu số nguyên (`int`) ngay khi Python nạp file JSON trong `transfer_server.py`. Đóng gói lại file `Tools/transfer_server.exe` mới và đẩy lên Git.
- Giảm chu kỳ đối chiếu mạng `ReconcileIntervalMs` từ 30 giây xuống còn **10 giây** trong `LeaderElectionService.cs` giúp phát hiện đổi Host nhanh gấp 3 lần.
- Thêm hàm tự động gọi `LoadTasksAsync()` nạp lại danh sách hồ sơ ngay khi nhận diện thay đổi trạng thái Host/Client trong `TaskListPage.xaml.cs`.

**File thay đổi:**
| File | Thay đổi |
|------|----------|
| `transfer_server.py` | Thêm hàm `safe_int()`, tự động ép kiểu `id`/`year` khi load JSON |
| `Tools/transfer_server.exe` | Đóng gói lại file chạy Python mới |
| `Services/LeaderElectionService.cs` | Giảm `ReconcileIntervalMs` xuống 10 giây |
| `Views/TaskListPage.xaml.cs` | Thêm `LoadTasksAsync()` trong sự kiện `OnLeaderModeChanged` |

### 2026-07-06 — Cập nhật danh sách hồ sơ tức thời qua HTTP Long Polling

**Vấn đề:**
Khi một máy trạm tạo mới/sửa/xóa hồ sơ, các máy trạm khác (Client) phải đợi chu kỳ quét tự động (15 giây) hoặc bấm nút Refresh thủ công mới nhìn thấy sự thay đổi. Người dùng muốn thay đổi này xuất hiện tức thời (real-time).

**Giải pháp:**
- **Phía Python Server**: Bổ sung endpoint `/api/tasks/wait_change` nhận tham số `mtime`. Server sẽ giữ kết nối (long polling) tối đa 20 giây và liên tục kiểm tra thời gian sửa đổi (mtime) của file `tasks.json`. Nếu file được sửa đổi (bởi Host hoặc Client), Server lập tức trả về phản hồi kèm theo `mtime` mới.
- **Phía C# Client**: Khi chuyển sang chế độ Client, ViewModel khởi động một Task chạy ngầm (`StartLongPolling`) liên tục gửi yêu cầu HTTP long polling tới Host. Nếu Host báo có thay đổi dữ liệu, Client ngay lập tức kích hoạt hàm nạp lại dữ liệu im lặng `LoadTasksAsync(true)` để cập nhật danh sách hồ sơ tức thời. Khi tắt hoặc đổi chế độ, vòng lặp long polling được giải phóng sạch sẽ.

**File thay đổi:**
| File | Thay đổi |
|------|----------|
| `transfer_server.py` | Bổ sung endpoint `/api/tasks/wait_change` hỗ trợ long polling theo file `tasks.json` mtime |
| `Tools/transfer_server.exe` | Đóng gói lại file chạy Python mới chứa route mới |
| `Services/ApiService.cs` | Bổ sung phương thức `CheckTaskChangeAsync` để gọi endpoint wait_change, định dạng mtime qua `InvariantCulture` chống lỗi dấu phẩy hệ điều hành tiếng Việt |
| `ViewModels/TaskListViewModel.cs` | Bổ sung các phương thức điều phối `StartLongPolling`, `StopLongPolling`, và vòng lặp check thay đổi ngầm |
| `Views/TaskListPage.xaml.cs` | Tích hợp bật/tắt Long Polling trong `OnNavigatedTo`, `OnNavigatedFrom` và `OnLeaderModeChanged` |

## Build notes

- Must use `-r win-x64` flag: `dotnet build -r win-x64 .\TaskApp_WinUI3.csproj`
- XAML compiler only works with explicit RID (otherwise `WindowsAppSDKSelfContained` error)
- Pre-existing XAML compiler environment issue — works via CLI with `-r win-x64`

## Config & data

- **`config.json`**: `SharedFolderUrl`, `AnchorIp`, `ApiPort`, `UserPaths` (username → OneDrive path), `UserEmails`
- **`local_settings.json`** (auto-generated): persisted settings for unpackaged mode
- **`scanned_folders.json`** (auto-generated): cached OneDrive folder mappings
- **Windows Credential Manager** (via `PasswordVault`): Neon PostgreSQL connection string
- **Neon PostgreSQL** (`leader_nodes` table): host tracking, lease, election (replaces `leader_registry.json`)
- **Data format**: JSON array of TaskItem in `{OneDriveRoot}/Năm {year}/TaskApp/tasks.json`
- **Legacy data**: also reads `tasks_legacy.json` (read-only, not overwritten)

## Next steps / todo

1. Fix `OnMenuEditTaskClick` — only edit Title/GroupId/Deadline, preserves Category/StartDate/DueDate
2. Add month/year filter ComboBox to TaskListPage toolbar (currently hardcoded)
3. Add user-based permission combo box to PermissionEditorDialog (populate from config)
4. Test Graph API restrict permissions flow end-to-end
5. Add loading indicators for async operations
6. Consider adding DI container for services

## File Explorer bug fixes (30/06)

### Bug 1: Double-click subfolder không navigate
**Root cause:** `FileList_DoubleTapped` có guard `if (node != null)` trước `NavigateToFolder`. Khi TreeViewNode chưa kịp populate (async timing), `FindTreeNode` trả null → im lặng không navigate.

**Fix:** Bỏ guard navigation. `FindTreeNode` chỉ dùng để expand TreeView, còn `NavigateToFolder` luôn chạy.

### Bug 2: TreeView không cập nhật sau giải nén
**Root cause:** `RefreshCurrentFolder()` chỉ update `FileListView.ItemsSource`, không động đến TreeViewNode → folder mới extract hiện trong file list nhưng TreeView không có mũi tên expand.

**Fix:** `RefreshCurrentFolderAsync()` rebuild cả TreeViewNode.Children từ ScanFolder mới, set `HasUnrealizedChildren` nếu có subfolder.

## Dependencies

| Package | Version |
|---|---|
| CommunityToolkit.Mvvm | 8.2.2 |
| Microsoft.Identity.Client (MSAL) | 4.61.3 |
| Microsoft.WindowsAppSDK | 2.0.1 |
| Microsoft.Windows.SDK.BuildTools | 10.0.28000.1839 |
| Python (for transfer_server.py) | 3.10+ |
| Flask (Python) | any |
| Npgsql | 8.0.6 |
