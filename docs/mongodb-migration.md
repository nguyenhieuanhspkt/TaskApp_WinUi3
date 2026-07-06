# MongoDB Migration — Dual-backend Leader Election

## Architecture

```
ILeaderElectionDb  ← common interface
├── NeonLeaderDbService   (PostgreSQL, giữ code cũ)
└── MongoLeaderService    (MongoDB, viết mới)

LeaderElectionService → inject ILeaderElectionDb (chọn theo config)
SettingsPage          → dropdown chọn Neon / MongoDB
LeaderDbSelector      → persist backend preference (db_backend.json)
```

## File changes

### New files
| File | Purpose |
|---|---|
| `Services/ILeaderElectionDb.cs` | Common interface cho leader election |
| `Services/NeonLeaderDbService.cs` | Wrap `IDatabaseService` + `LeaderDbService` cũ |
| `Services/MongoLeaderService.cs` | MongoDB implementation mới |
| `Services/LeaderElectionConstants.cs` | `LeaseSeconds = 5700` (shared) |
| `Helpers/LeaderDbSelector.cs` | Persist backend preference |
| `docs/mongodb-migration.md` | This file |

### Modified files
| File | Changes |
|---|---|
| `App.xaml.cs` | DI: thêm `NeonLeaderDbService`, `MongoLeaderService`; factory cho `ILeaderElectionDb` |
| `Services/LeaderElectionService.cs` | Inject `ILeaderElectionDb` thay `IDatabaseService`; thêm `SwitchBackendAsync` |
| `Helpers/CredentialHelper.cs` | Tách Neon/Mongo methods riêng |
| `Views/SettingsPage.xaml` | Thêm `DbBackendCombo` dropdown |
| `Views/SettingsPage.xaml.cs` | DB handlers hỗ trợ cả 2 backend |
| `TaskApp_WinUI3.csproj` | Thêm `MongoDB.Driver 2.30.0` |

### Unchanged (kept for backward compat)
| File | Notes |
|---|---|
| `Services/IDatabaseService.cs` | Vẫn dùng cho Neon |
| `Services/DatabaseService.cs` | Vẫn dùng cho Neon (đổi `GetNeonConnectionString`) |
| `Services/LeaderDbService.cs` | Vẫn dùng cho Neon |
| `Helpers/ConnectionStringHelper.cs` | Vẫn dùng cho Neon |

## Switching backend

### In Settings UI
1. User mở Settings → User tab → DB config card
2. Chọn backend từ dropdown: **Neon PostgreSQL** hoặc **MongoDB Atlas**
3. Nhập connection string tương ứng
4. Bấm **Kiểm tra kết nối** → lưu vào Credential Manager
5. Backend preference tự động lưu vào `%LOCALAPPDATA%\TaskApp_WinUI3\db_backend.json`

### At runtime
- `LeaderDbSelector.ActiveBackend` quyết định backend nào được dùng
- `App.xaml.cs` đọc preference này khi khởi tạo DI
- `LeaderElectionService.SwitchBackendAsync(newDb)` cho phép switch
- Restart app để áp dụng backend mới hoàn toàn

### Credential Manager keys
| Key | Resource | Username |
|---|---|---|
| Neon | `TaskApp_DB` | `DbConnectionString` |
| MongoDB | `TaskApp_DB_Mongo` | `MongoConnectionString` |

## MongoDB document schema

Collection: `taskapp.leader_nodes`

```json
{
  "_id": "hieuna_DESKTOP-A1B2_ABC123",
  "node_id": "hieuna_DESKTOP-A1B2_ABC123",
  "user_name": "hieuna",
  "machine_name": "DESKTOP-A1B2",
  "ip": "192.168.1.100",
  "status": "active",
  "can_host": true,
  "device_priority": 1,
  "started_at": ISODate("..."),
  "last_seen": ISODate("..."),
  "lease_expire": ISODate("..."),
  "updated_at": ISODate("...")
}
```

Indexes: `{ node_id: 1 }` (unique) + `{ status: 1, lease_expire: 1 }`

## Connection strings

### Neon (PostgreSQL)
```
Host=ep-xxx.us-east-1.aws.neon.tech;Database=neondb;Username=user;Password=pass;SSL Mode=Require
```

### MongoDB Atlas
```
mongodb+srv://user:pass@cluster.xxxxx.mongodb.net/taskapp?retryWrites=true&w=majority
```

## Git branches

| Branch | Content |
|---|---|
| `toi-uu-activity-feed` | Code gốc trước khi có Neon fixes |
| `neon` | Snapshot toàn bộ code Neon (gồm Neon fixes) |
| `mongodb-migration` | Implement dual-backend Neon + MongoDB |
