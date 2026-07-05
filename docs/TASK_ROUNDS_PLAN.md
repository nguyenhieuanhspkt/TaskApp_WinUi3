# Kế hoạch: TaskRounds + CustomSteps + StepInsight

## Mục tiêu trải nghiệm

> **App thụ động ghi lại lịch sử gửi/nhận (rounds), cho phép user tự định nghĩa steps cho task đặc thù (custom type), và gợi ý bước tiếp theo — nhưng chỉ hiển thị khi user chủ động mở (expand). Không ảnh hưởng đến người dùng cơ bản.**

## Kiến trúc tổng thể

```
TaskItem
├── Type: "standard" | "custom"
├── Chung: Id, Title, Author, Folder, Year, Deadline...
│
├── [standard]                           [custom]
│   ├── Status: doing/sent/done          ├── Status = current step name
│   ├── Rounds[] (auto, Gửi/Nhận)        ├── Steps[] (workflow chính)
│   ├── Steps[] (optional extras)        ├── Step cuối done = hoàn thành
│   ├── FinalReviewDialog                ├── Không FinalReview
│   └── Action: Gửi/Nhận/Xong            └── Action: Bước tiếp / Hoàn thành
│
└── StepInsightService (Lv1 rules)
    ├── Next step từ step order
    ├── Gợi ý "chờ nhận lại" khi đã gửi
    ├── Cảnh báo quá hạn
    └── Stuck detection (step kéo dài bất thường)
```

## Rich data, Thin UI

| Nguyên tắc | Áp dụng |
|---|---|
| **Tự động sinh** | Round tạo tự động khi Gửi. Step do user định nghĩa. |
| **Lưu luôn** | Mọi task đều có Rounds[] + Steps[] trong JSON. |
| **UI mặc định ẩn** | Card giống hệt cũ. Không có expand, không insight. |
| **Expand opt-in** | Click ▶ mới thấy rounds + steps + insight. |
| **Cadence độc lập** | Rounds/steps là data. Sync cadence do SyncController riêng. |
| **Không block** | Steps không ảnh hưởng status, không bắt buộc. |

## Data Model

### `Models/TaskRound.cs` (NEW)

```csharp
public class TaskRound
{
    public int RoundNumber { get; set; }
    public string SentDate { get; set; } = "";
    public string ReceivedDate { get; set; } = "";
    public List<string> SentFiles { get; set; } = [];
    public List<string> ReceivedFiles { get; set; } = [];
    public string Notes { get; set; } = "";
}
```

### `Models/CustomStep.cs` (NEW)

```csharp
public class CustomStep
{
    public string Name { get; set; } = "";
    public bool IsCompleted { get; set; }
    public string CompletedDate { get; set; } = "";
    public string CompletedBy { get; set; } = "";
    public int SortOrder { get; set; }
}
```

### `Models/TaskInsight.cs` (NEW)

```csharp
public class TaskInsight
{
    public string NextStepLabel { get; set; } = "";
    public string Summary { get; set; } = "";
    public string Alert { get; set; } = "";
    public bool IsStuck { get; set; }
}
```

### `Models/TaskItem.cs` (sửa)

```csharp
[JsonPropertyName("type")]
public string Type { get; set; } = "standard";

[JsonPropertyName("rounds")]
public List<TaskRound> Rounds { get; set; } = [];

[JsonPropertyName("custom_steps")]
public List<CustomStep> CustomSteps { get; set; } = [];

// Computed
[JsonIgnore] public bool IsCustom => Type == "custom";
[JsonIgnore] public bool IsExpanded { get; set; }
[JsonIgnore] public int RoundCount => Rounds?.Count ?? 0;
[JsonIgnore] public TaskInsight CurrentInsight { get; set; }
```

## Service Layer

### `Services/TaskService.cs` (sửa)

| Method | Chức năng |
|---|---|
| `UpdateStatusAsync(task, "sent")` | Tạo round mới + SentDate |
| `UpdateStatusAsync(task, "doing")` | Set ReceivedDate cho round đang mở |
| `FinalizeTaskAsync(task, report)` | Set ReceivedDate round cuối (nếu thiếu) |
| `AddStepAsync(task, name)` | Thêm step vào CustomSteps |
| `ToggleStepAsync(task, index)` | Toggle done, ghi ngày+người |
| `RemoveStepAsync(task, index)` | Xóa step |
| `ReorderStepsAsync(task, steps)` | Sắp xếp lại steps |
| `MigrateRoundsFromHistoryAsync(task)` | Parse history text → rounds (1 lần) |

### `Services/StepInsightService.cs` (NEW)

Rules engine (Lv1):

| Rule | Input | Output |
|---|---|---|
| **Step order** | Steps[] + current incomplete | "Bước tiếp: {nextStep}" |
| **Round cycle** | Last round: sent & !received | "Đã gửi {n} ngày, chờ nhận lại" |
| **Overdue** | Deadline < Today | "🔴 Quá hạn {n} ngày" |
| **Stuck** | Step duration > 2x average | "⚠️ Step kéo dài ({n} ngày)" |
| **Assignee** | TargetUser | "Chờ phản hồi từ {user}" |

## UI — Card Expand

### Chưa expand — giống hệt hiện tại

Card giống hệt, chỉ thêm 1 dòng expand button nếu có rounds/steps:

```
┌──────────────────────────────────────────┬─────────────────┐
│ [Thẩm tra] Title              [Đang xử lý]│
│ Chi · 2026 · Folder · G001  [Gửi][⋯]     │
│ 📅 01/06 · ⏰ 15/06                       │
│ ▶ 2 vòng · 3 bước                        │
└──────────────────────────────────────────┴─────────────────┘
```

### Đã expand

```
┌──────────────────────────────────────────┬─────────────────┐
│ ...giống như trên...                                    │
│ ▼ Chi tiết                                              │
│ ───────────────────────────────────────────┐             │
│ 🔄 Vòng gửi/nhận                           │             │
│   Vòng 1: Gửi 10/06 · Nhận 15/06           │             │
│   Vòng 2: Gửi 20/06 (chờ nhận lại)         │             │
│ ───────────────────────────────────────────│             │
│ 💡 Đã gửi 5 ngày, chờ nhận lại từ Kiệt.     │             │
│    Cân nhắc đôn đốc nếu cần.                │             │
│ ───────────────────────────────────────────│             │
│ 📋 Các bước                   3/5 ✅        │             │
│   ✅ Đã trình ký              Chi 12/06    │             │
│   ✅ Gửi email                Chi 12/06    │             │
│   ⬜ Chờ phê duyệt                          │             │
│   [+ Thêm bước]                             │             │
│ └───────────────────────────────────────────┘             │
└──────────────────────────────────────────────────────────┘
```

### Custom type (feature-gated)

Card thích ứng: không Gửi/Nhận, thay bằng "Bước tiếp":

```
┌──────────────────────────────────────────┬─────────────────┐
│ [📋 Báo cáo] Báo cáo tháng 6      [3/5 Soạn thảo]        │
│ Chi · 2026 · Folder                 [Bước tiếp][⋯]       │
│ 📅 01/06 · ⏰ 15/06                                       │
└──────────────────────────────────────────┴─────────────────┘
```

## Task Creation

### Standard (default) — giống hiện tại

### Custom (khi bật flag)

Thêm type toggle: **📋 Thẩm định** / **📝 Khác**

Nếu chọn "Khác": input list tên các bước:
```
[Các bước thực hiện]
[Nhập tên bước]  [+]
1. Nháp
2. Soạn thảo
3. Trình duyệt
4. Hoàn thành
```

## FinalReviewDialog — cải tiến

Hiện tại: parse history text → fragile.

Mới: prefill từ `task.Rounds[]`
```csharp
prefill.FirstSentDate  = task.Rounds?.FirstOrDefault()?.SentDate;
prefill.SentCount      = task.Rounds?.Count ?? 0;
```

Custom type: không có FinalReview. Step cuối done → auto "Hoàn thành".

## Safety & Rollout

### Feature flag (config.json)

```json
{
  "enable_custom_task_type": false
}
```

### Implementation order

| Step | Nội dung | UI impact | Rollback |
|---|---|---|---|
| **1** | Model + Service | **0** | Revert 1 commit |
| **2** | Expand UI | Chỉ khi click ▶ | Revert 2 commits |
| **3** | Custom type + creation | Flag=false: 0 | Tắt flag |
| **4** | FinalReview + Migration | Prefill chính xác hơn | Revert 4 commits |

### Migration

- Task cũ: `Type` default "standard" → không cần migration
- History text → rounds: parse 1 lần trong `LoadTasksAsync`

## Files summary

| # | File | Status |
|---|---|---|
| 1 | `Models/TaskRound.cs` | **NEW** |
| 2 | `Models/CustomStep.cs` | **NEW** |
| 3 | `Models/TaskInsight.cs` | **NEW** |
| 4 | `Services/StepInsightService.cs` | **NEW** |
| 5 | `Models/TaskItem.cs` | SỬA |
| 6 | `Services/TaskService.cs` | SỬA |
| 7 | `Views/TaskListPage.xaml` | SỬA |
| 8 | `Views/TaskListPage.xaml.cs` | SỬA |
| 9 | `Views/NewTaskDialog.xaml` (+ .cs) | SỬA |
| 10 | `Views/FinalReviewDialog.xaml.cs` | SỬA |
| 11 | `config.json` | SỬA |
| 12 | `docs/TASK_ROUNDS_PLAN.md` | **NEW** |
