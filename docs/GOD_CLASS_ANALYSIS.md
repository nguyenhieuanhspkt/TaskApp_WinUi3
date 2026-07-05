# God Class Analysis — WinUI3 Codebase

## Tiêu chí nhận biết

| Tiêu chí | Cảnh báo (vàng) | Nguy hiểm (đỏ) |
|---|---|---|
| **Số dòng** | > 500 | > 1000 |
| **Số method** | > 20 | > 40 |
| **Số trách nhiệm** (distinct concerns) | > 5 | > 8 |
| **Trộn UI + logic** | Code-behind > 200 dòng | Code-behind > 500 dòng |
| **Dependency fan-out** (services referenced) | 5–7 | > 7 |

## Kết quả khảo sát

```
File                        Lines   Methods  Trách nhiệm  Mức độ
────────────────────────────────────────────────────────────────
TaskListPage.xaml.cs        1716     60       10+          🔴 CRITICAL
SettingsPage.xaml.cs        1001     35       8            🔴 CRITICAL
GraphApiService.cs           712     14       5            🟡 CAO
DashboardPage.xaml.cs        646      9       6            🟡 CAO
FileExplorerPage.xaml.cs     636     27       5            🟡 CAO
ApiService.cs                612     25       5            🟡 CAO
EmailAssignmentService.cs    497     13       3            🟢 TB
SharePointListService.cs     445      2       2            🟢 TB (ít method)
TaskListViewModel.cs         483     29       6            🟡 CAO
TaskService.cs               447     14       3            🟢 TB
SettingsService.cs           458     15       2            🟢 TB
LanTransferService.cs        402     10       3            🟢 TB
```

## Chi tiết God Class

### 1. `TaskListPage.xaml.cs` — 1716 dòng — CẤP BÁCH

60 private methods, 10+ trách nhiệm:
```
TaskListPage
├── Send/Receive/Done actions
├── Context menu build + dispatch
├── Word export (template + miniword)
├── PDF vault
├── Quick-create panel
├── Notifications (InfoBar)
├── Email integration
├── Permission management
├── Transfer link
├── Search timer
├── Pagination
└── File picker + dialogs
```

### 2. `SettingsPage.xaml.cs` — 1001 dòng — CẤP BÁCH

35 private methods, 8 trách nhiệm:
```
SettingsPage
├── EWS config
├── Private folder config
├── Diagnostics panel
├── Log viewer
├── Admin elevation
├── Orphan task scanner
├── User path editor
└── Config save/load
```

### 3. `TaskListViewModel.cs` — 483 dòng — CAO

29 methods, 29 properties, 6 trách nhiệm:
```
TaskListViewModel
├── Task CRUD delegation
├── Filter + Search + Pagination
├── Email assignment integration
├── Permission checking
├── Auto-refresh timer
└── Activity sidebar state
```

### 4. `GraphApiService.cs` — 712 dòng — CAO

Chứa nested type `DriveInfoCache` + `PermissionInfo`. Nên tách cache riêng.

## Đề xuất tái cấu trúc

| Class | Giải pháp | File mới |
|---|---|---|
| **TaskListPage** | Tách export → `ReportService`. Tách action handlers → `TaskActionsHandler` | `Services/ReportService.cs` (done), `Helpers/TaskActionsHandler.cs` |
| **SettingsPage** | Tách diagnostics + log viewer → `DiagnosticsPage` | `Views/DiagnosticsPage.xaml(.cs)` |
| **TaskListViewModel** | Tách email → `EmailAssignmentViewModel` | `ViewModels/EmailAssignmentViewModel.cs` |
| **ApiService** | Tách JSON read/write → `LocalFileStore` | `Services/LocalFileStore.cs` |
| **GraphApiService** | Tách `DriveInfoCache` → file riêng | `Helpers/DriveCache.cs` |

## Ưu tiên

1. **Đã làm**: `ReportService` — Vault + Export được tách khỏi code-behind
2. **Tiếp theo**: `TaskListPage` — tách action handlers khỏi page
3. **Sau**: `SettingsPage` — tách Diagnostics
4. **Cuối**: `TaskListViewModel` — tách Email + Pagination

## Tiến độ tái cấu trúc

| Ngày | Class | Hành động | Dòng giảm |
|---|---|---|---|
| 2026-07-05 | TaskListPage | Tách ExportWordReportAsync + helpers → ReportService (1716→1616 dòng) | −100 |
