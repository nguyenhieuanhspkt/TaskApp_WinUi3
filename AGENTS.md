# AGENTS.md — TaskApp_WinUI3 (EVN Thẩm định)

## Architecture

**MVVM** (Model-View-ViewModel) with Service layer. C# / .NET 8 / WinUI 3.

```
App.xaml.cs → MainWindow → Frame navigation
  ├── LoginPage        — user selection, MSAL login, OneDrive Cloud sync
  ├── TaskListPage     — main task list + sidebar + context menu
  │   └── TaskListViewModel — data binding, filter, commands
  │       ├── TaskService       — business logic (port from PyQt5 TaskPresenter)
  │       ├── ApiService        — CRUD JSON + OneDrive Cloud folder ops
  │       ├── GraphApiService   — MSAL + Microsoft Graph API
  │       └── LanTransferService — Flask LAN file transfer server
  ├── SettingsPage     — admin/user config
  └── DashboardPage    — statistics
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
| `transfer_server.py` | Flask file upload server (Python) | ✅ Added `__main__` entry point (env vars) |

## Features implemented

- **Task CRUD**: create (with folder + auto ID + restrict permissions), update, soft delete (rename to `_đã xóa`)
- **Filter**: by status (doing/sent/done), month, year, search query
- **Permissions**: `IsAdmin` from `shared_folder_config.json`, `CanModify`, `CanAccessFolder`, owner mapping (Chinvn→admins, Kietnht→tuank, etc.)
- **Graph API**: MSAL login, OneDrive folder ops, invite/revoke permissions
- **Auto-refresh**: 200s timer reloads task list
- **LAN file transfer**: Flask server on port 3000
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
      → reads tasks.json + tasks_legacy.json from OneDrive local
    → ApplyFilter + UpdateTaskPaths
```

### Create task
```
TaskListPage → NewTaskForm dialog
  → ApiService.CreateAndSecureFolderAsync (OneDrive Cloud)
  → ViewModel.TaskService.CreateTaskAsync
    → ClaimDeletedFolder or GetMaxPhysicalId + CreateTaskFolder
    → ApiService.CreateTaskAsync (save JSON)
    → TaskService.RestrictFolderPermissionsAsync (Graph API)
```

### Delete task
```
Context menu → ViewModel.DeleteTaskAsync
  → TaskService.DeleteTaskAsync
    → ApiService.MarkFolderDeleted (local folder → _đã xóa)
    → ApiService.RenameFolderOnDeleteAsync (Cloud folder → _đã xóa)
    → ApiService.DeleteTaskAsync (remove from JSON)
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

## Build notes

- Must use `-r win-x64` flag: `dotnet build -r win-x64 .\TaskApp_WinUI3.csproj`
- XAML compiler only works with explicit RID (otherwise `WindowsAppSDKSelfContained` error)
- Pre-existing XAML compiler environment issue — works via CLI with `-r win-x64`

## Config & data

- **`config.json`**: `SharedFolderUrl`, `UserPaths` (username → OneDrive path), `UserEmails`
- **`local_settings.json`** (auto-generated): persisted settings for unpackaged mode
- **`scanned_folders.json`** (auto-generated): cached OneDrive folder mappings
- **Data format**: JSON array of TaskItem in `{OneDriveRoot}/Năm {year}/TaskApp/tasks.json`
- **Legacy data**: also reads `tasks_legacy.json` (read-only, not overwritten)

## Next steps / todo

1. Fix `OnMenuEditTaskClick` — only edit Title/GroupId/Deadline, preserves Category/StartDate/DueDate
2. Add month/year filter ComboBox to TaskListPage toolbar (currently hardcoded)
3. Add user-based permission combo box to PermissionEditorDialog (populate from config)
4. Test Graph API restrict permissions flow end-to-end
5. Add loading indicators for async operations
6. Consider adding DI container for services

## Dependencies

| Package | Version |
|---|---|
| CommunityToolkit.Mvvm | 8.2.2 |
| Microsoft.Identity.Client (MSAL) | 4.61.3 |
| Microsoft.WindowsAppSDK | 2.0.1 |
| Microsoft.Windows.SDK.BuildTools | 10.0.28000.1839 |
| Python (for transfer_server.py) | 3.10+ |
| Flask (Python) | any |
