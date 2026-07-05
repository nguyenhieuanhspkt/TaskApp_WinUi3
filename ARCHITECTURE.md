# TaskApp_WinUI3 — Kiến trúc chi tiết

## Mô hình MVVM + Service Layer

```
App.xaml.cs → MainWindow → Frame navigation
  ├── LoginPage
  ├── TaskListPage
  │   └── TaskListViewModel
  │       ├── TaskService              — logic nghiệp vụ, filter, permissions
  │       ├── ApiService               — CRUD JSON (3 chế độ)
  │       ├── LeaderElectionService    — Anchor ping, multi-file election
  │       ├── GraphApiService          — MSAL + Microsoft Graph API
  │       └── LanTransferService       — Flask LAN server
  ├── FileExplorerPage
  ├── DashboardPage
  └── SettingsPage
```

## 3 chế độ hoạt động của ApiService

| Chế độ | Mô tả | Kích hoạt |
|---|---|---|
| **Host** | Chạy Flask API server local, đọc/ghi JSON trực tiếp, các client gọi tới | Node thắng bầu cử leader |
| **Client** | Gọi HTTP API tới host qua LAN, kèm header `X-User-Name` + `X-User-IP` | Có host online trong LAN |
| **Standalone** | Đọc/ghi JSON trực tiếp, đồng bộ qua OneDrive tự nhiên | Không ping được Anchor IP |

## Giao thức LAN Anchor (LAP) & Multi-file Leader Election

### Kiến trúc lưu trữ

Mỗi node ghi **tệp riêng** — không ghi đè tệp của node khác:

```
{OneDriveRoot}/leader/
  node_hieuna_DESKTOP-7JG01K_001B44.json
  node_chinvn_DESKTOP-ABC123_3C970E.json
  ...
```

`NodeId = {UserName}_{MachineName}_{MacSuffix}` (6 ký tự đầu MAC) — unique tuyệt đối.

### Vòng đời Lease

- Mỗi node heartbeat 3-4s/lần, `LeaseExpire = now + 10s`
- **ALIVE**: `now < LeaseExpire`
- **EXPIRED**: `now >= LeaseExpire` — node chết, bỏ qua khi bầu cử

### Giải thuật bầu cử

```
Bước 1: Đọc tất cả node_*.json → lọc alive node
Bước 2: Mỗi user chọn 1 node đại diện:
          OrderBy(DevicePriority).ThenBy(Ip).ThenBy(NodeId).First()
Bước 3: Từ danh sách đại diện, chọn Leader toàn cục:
          OrderBy(UserPriority).ThenBy(Ip).ThenBy(NodeId).First()
```

Thứ tự ưu tiên user: `hieuna=1` → `chinvn=2` → `hoangbh=3` → `kietnht=4` → others=99.

### Khởi động

```
InitializeAsync()
├── PingAnchor (timeout 2s) → FAIL → standalone, return
└── OK:
     ├── WriteSelfNode()              // heartbeat
     ├── await Task.Delay(500)        // warm-up sync
     ├── WriteSelfNode()              // refresh LeaseExpire
     ├── LoadAllNodes → ResolveLeader → ApplyMode
     └── StartReconciliationLoop()
```

### Reconciliation Loop (chạy trên ALL nodes)

```csharp
while (running) {
  WriteSelfNode()
  if (counter % 5 == 0) RecheckLan()  // mất LAN → standalone
  LoadAllNodes → ResolveLeader → ApplyMode
  await Task.Delay(3000-4000 + jitter)
}
```

- **Self-demotion**: Nếu node ưu tiên hơn xuất hiện, host tự demotion thành client (3-4s).
- **Recovery**: API fail → gọi `ReconcileNowAsync()` → đọc lại → resolve leader mới → apply mode ngay.

### Cơ chế an toàn

| Cơ chế | Mô tả |
|---|---|
| Warm-up sync | Write → 500ms → Write trước khi đọc lần đầu |
| Atomic write | Ghi `*.tmp` → `File.Move` đè file thật |
| Cache 200ms | `LoadAllNodes()` cache 200ms trong cùng iteration |
| SemaphoreSlim | Chống concurrent reconcile |
| LAN re-check | Mỗi 5 iteration re-ping Anchor |
| Standalone cleanup | Stop loop + MarkShutdown |
| Bỏ qua file lỗi | JSON hỏng / `.tmp` không crash app |

## Data flow

### Load tasks

```
TaskListPage.OnNavigatedTo → ViewModel.Initialize()
  → StartAutoRefresh(200s)
  → LoadTasksAsync()
    → ApiService.GetTasksAsync() (30s cache)
      → Host: reads tasks.json + tasks_legacy.json
      → Client: GET /api/tasks từ host
      → Standalone: reads tasks.json trực tiếp
    → ApplyFilter + UpdateTaskPaths
```

### Create task

```
NewTaskForm dialog → TaskService.CreateTaskAsync
  → ClaimDeletedFolder / GetMaxPhysicalId + CreateTaskFolder
  → ApiService.CreateTaskAsync (save JSON)
    → Host: writes JSON trực tiếp
    → Client: POST /api/tasks → host writes JSON
    → Standalone: writes JSON trực tiếp
  → TaskService.RestrictFolderPermissionsAsync (Graph API)
```

### Delete task

```
Context menu → DeleteTaskAsync
  → TaskService.DeleteTaskAsync
    → ApiService.MarkFolderDeleted (folder → _đã xóa)
    → ApiService.DeleteTaskAsync (remove từ JSON)
      → Host/Client/Standalone: tuỳ mode
```

## Quản lý lưu trữ OneDrive & Graph API

- **Drive ID resolve**: `GET /sites/{host}:/{path}:/drive?$select=id` — cache theo URL
- 2 URL cấu hình: `SharedFolderUrl` (Hiếu) + `PrivateFolderUrl` (Hoàng)
- Private task path: `{UserPrivatePath}/Năm {year}/{privateName}/{taskFolder}`
- Restrict permissions: invite/revoke qua Graph API cho từng folder

### File coordination

| File | Vai trò | Nơi lưu |
|---|---|---|
| `leader/node_{NodeId}.json` | Heartbeat, lease, priority | OneDrive |
| `Năm {y}/TaskApp/tasks.json` | Task data (source of truth) | OneDrive |
| `Năm {y}/TaskApp/tasks_legacy.json` | Lịch sử (read-only) | OneDrive |

## Windows Job Object cho Flask server

- P/Invoke: `CreateJobObject`, `SetInformationJobObject`, `AssignProcessToJobObject`
- Flag `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`
- App crash / kill → OS tự động kill toàn bộ cây tiến trình Python
- Health-check poll 5s + fallback `python`/`python3`/`py`

## Live Node Status UI

Click chấm tròn trạng thái trên toolbar:

```
🟢 HOST  (hieuna_DESKTOP-7JG01K_001B44)
▶ hieuna_DESKTOP-7JG01K  (lease 9s)
  chinvn_LAPTOP-8AB23C   (lease 7s)
⚫ kietnht_PC             (expired)
```

- 🟢 Node mình | 🔵 Node khác alive | ⚫ Node expired
- Refresh tự động mỗi 5 giây

## So sánh: Single-file cũ vs Multi-file mới

| Single-file (`leader_registry.json`) | Multi-file (hiện tại) |
|---|---|
| Race condition khi nhiều node ghi cùng file | ✅ Mỗi node ghi file riêng |
| Split-brain cửa sổ 5-15s | ✅ ~0 |
| Client không biết leader thay đổi | ✅ Reconciliation loop trên ALL nodes |
| Phụ thuộc OneDrive sync time | ✅ Chỉ cần đọc |
| Successor handoff phức tạp | ✅ Tự động recompute |
