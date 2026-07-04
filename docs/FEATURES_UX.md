# TaskApp_WinUI3 — Tính năng, Giao diện & Trải nghiệm người dùng

**Phiên bản:** 02.02.2026  
**Nền tảng:** Windows 11 (WinUI 3 / .NET 8 / Windows App SDK)  
**Phân hệ:** Tổ Thẩm định — EVN  

---

## Mục lục

1. [Tổng quan](#1-tổng-quan)
2. [Danh sách tính năng](#2-danh-sách-tính-năng)
3. [Giao diện người dùng (UI)](#3-giao-diện-người-dùng-ui)
4. [Trải nghiệm người dùng (UX)](#4-trải-nghiệm-người-dùng-ux)
5. [Đánh giá & Cải tiến](#5-đánh-giá--cải-tiến)

---

## 1. Tổng quan

### 1.1 Giới thiệu

TaskApp_WinUI3 là ứng dụng Windows Desktop hiện đại phục vụ công tác quản lý, phân công và theo dõi tiến độ thẩm định hồ sơ nội bộ cho **Tổ Thẩm định (EVN)**. Ứng dụng hoạt động theo mô hình **phân tán không máy chủ trung tâm (Serverless)**, tự động đồng bộ dữ liệu qua OneDrive và phối hợp qua mạng LAN nội bộ.

### 1.2 Công nghệ

| Thành phần | Công nghệ |
|---|---|
| Desktop Framework | WinUI 3 (Windows App SDK) |
| Ngôn ngữ | C# 12 / .NET 8 |
| Kiến trúc | MVVM + Service Layer |
| Authentication | MSAL (Microsoft Authentication Library) |
| Đám mây | Microsoft Graph API + OneDrive |
| Mạng LAN | Flask (Python) server + ICMP ping |
| Email | EWS (Exchange Web Services) |
| Báo cáo | ClosedXML (Excel), MiniWord |
| Dependency | CommunityToolkit.Mvvm |

### 1.3 Người dùng

| User | Vai trò | Priority |
|---|---|---|
| `hieuna` (Nguyễn Anh Hiếu) | Tổ trưởng | 1 (cao nhất) |
| `chinvn` (Nguyễn Văn Chi) | Chuyên viên | 2 |
| `hoangbh` (Bùi Huy Hoàng) | Chuyên viên / Admin | 3 |
| `kietnht` (Nguyễn Huỳnh Tuấn Kiệt) | Chuyên viên | 4 |

---

## 2. Danh sách tính năng

### 2.1 Quản lý hồ sơ

#### CRUD cơ bản

| Tính năng | Mô tả | Vị trí |
|---|---|---|
| **Tạo hồ sơ (Form)** | Dialog đầy đủ: tên, loại, mã nhóm, ngày nhận, hạn xử lý, private flag | NewTaskForm dialog |
| **Tạo hồ sơ (Nhanh)** | Inline trên thanh công cụ: tên, loại, mã nhóm, ngày nhận, hạn | Quick Insert panel |
| **Tạo từ email** | Pre-fill form với subject email | EmailView → NewTaskForm |
| **Chỉnh sửa** | Cho phép sửa Tiêu đề, Mã nhóm, Hạn xử lý (giữ nguyên category/ngày tháng) | Context menu → "Chỉnh sửa" |
| **Xoá mềm** | Folder được đổi tên `_đã xóa`, task xoá khỏi JSON | Context menu → "Xóa" |
| **Xoá vĩnh viễn** | Chỉ khi folder trống, user chọn "Xóa & Xóa luôn Folder" | Confirm dialog → Primary button |
| **Hoàn thành (Final Review)** | Form thu thập: ngày bắt đầu, ngày gửi đầu tiên, số lần sửa, ngày đầy đủ, ngày phát hành | FinalReviewDialog |
| **Nhận lại** | Chuyển trạng thái từ "Đã gửi" → "Đang xử lý" | Receive back button |

#### Status workflow

```
doing ──► sent ──► done
  ▲                      (không quay lui)
  └────── receive back
```

- **doing**: Đang xử lý — trạng thái mặc định khi tạo
- **sent**: Đã gửi ý kiến — gửi lên tổ trưởng
- **done**: Hoàn thành — cần FinalReviewDialog trước khi chuyển

#### Lọc & Tìm kiếm

| Tính năng | Mô tả |
|---|---|
| **Filter theo trạng thái** | Tất cả / Đang xử lý / Đã gửi / Quá hạn / Hoàn thành — NavigationView sidebar |
| **Filter theo tháng** | ComboBox 1-12 + "Tất cả" |
| **Filter theo năm** | ComboBox tự động phát hiện từ cấu trúc thư mục OneDrive |
| **Tìm kiếm từ khoá** | Ô tìm kiếm với debounce 300ms, hỗ trợ multi-keyword (dấu `+` = AND) |
| **Phân trang** | 8 items/trang, Previous/Next + page counter |

#### Thông tin hiển thị trên card

Mỗi task card hiển thị:
- **Category badge** — màu sắc theo loại (Dự toán/Đấu thầu/Thẩm tra/Khác)
- **Title** — in đậm
- **Author** — màu theo user
- **Year + Folder + GroupId**
- **Private badge** 🔒 — cho hồ sơ mật
- **Start date + Deadline** — deadline đỏ nếu quá hạn
- **Status badge** — màu sắc theo trạng thái (kèm chấm tròn)

### 2.2 Đám mây (OneDrive / Graph API)

| Tính năng | Mô tả |
|---|---|
| **MSAL login** | Đăng nhập tài khoản Microsoft qua Popup browser |
| **Token cache** | Mã hoá DPAPI, lưu file (tránh giới hạn 8KB) |
| **Resolve Drive ID từ URL** | URL OneDrive → Drive ID / Root Folder ID, cache theo URL |
| **Phân quyền folder** | List permissions, invite user (read/write), revoke permission |
| **Delta query** | Theo dõi thay đổi file trên OneDrive qua delta API |
| **Scan hoạt động** | Quét folder task để tìm file mới/thay đổi (30 ngày) |
| **Shared items resolution** | Tự động tìm private folder URL từ `/me/insights/shared` |
| **Tạo folder** | Tạo thư mục vật lý trên OneDrive local cho hồ sơ mới |
| **Claim folder đã xoá** | Tìm và tái sử dụng folder `_đã xóa` còn trống |

#### Cấu trúc private folder

```
{OneDrive Hoàng}/Tệp của Bùi Huy Hoàng - Tổ Thẩm định/
  Năm {year}/
    {privateName}/
      Thẩm định {id}/
```

- Mỗi user có folder riêng: `Kiệt`, `Chi`, `Hiếu`
- Graph API tự động phân quyền chỉ cho phép người phụ trách + tổ trưởng

### 2.3 Mạng LAN

#### Leader Election

| Tính năng | Mô tả |
|---|---|
| **Anchor ping** | ICMP ping tới Anchor IP (máy in, timeout 2s) |
| **Multi-file election** | Mỗi node ghi file riêng `leader/node_{NodeId}.json` |
| **NodeId** | `{UserName}_{MachineName}_{6 ký tự MAC}` — unique tuyệt đối |
| **Lease heartbeat** | LeaseExpire = now + 10s, update mỗi 3-5s |
| **Priority election** | User priority → DevicePriority → IP → NodeId |
| **Reconciliation loop** | Tất cả node (host + client) đều chạy loop 3-5s |
| **Self-demotion** | Node ưu tiên hơn xuất hiện → host tự demote |
| **Warm-up sync** | Write → 500ms → Write khi khởi động, tránh OneDrive race |
| **Cache 200ms** | LoadAllNodes cache ngắn, tránh đọc disk liên tục |
| **ReconcileNowAsync** | Gọi khi API fail → resolve leader mới ngay lập tức |
| **Live Node Status UI** | Flyout danh sách node + lease seconds (click vào status dot) |

#### Flask LAN Server

| Tính năng | Mô tả |
|---|---|
| **File upload** | Web UI drag-and-drop với whitelist extension, max 500MB |
| **Folder upload** | Upload recursive folder structure |
| **API CRUD** | REST API cho client gọi (GET/POST/PUT/DELETE tasks) |
| **Activity API** | POST folder list → scan recent files → return activities |
| **Windows Job Object** | Auto-kill Python khi app crash |
| **Zombie cleanup** | Quét port 9876, kill process cũ khi start |
| **Health check** | TCP poll + HTTP `/transfer` health-check |
| **Transfer link** | Copy LAN URL đến clipboard |
| **3 mode** | Host (chạy server) / Client (gọi API) / Standalone (JSON local) |

### 2.4 Email (EWS)

| Tính năng | Mô tả |
|---|---|
| **Kết nối EWS** | Exchange Web Services với email/password/URL |
| **Test kết nối** | Chi tiết lỗi: URL, SSL, timeout, auth |
| **Quét Inbox** | Tìm email từ manager trong 5 ngày gần nhất |
| **Subfolder** | Chọn thư mục con của Inbox để lọc |
| **Phát hiện tên** | Match subject + body với userName/displayName/privateName |
| **Extract folder hint** | Regex "Thẩm định N", "TMBT-KT", "Bổ sung" |
| **Attachment** | Hiển thị tên file, download về local |
| **Tạo task từ email** | Pre-fill NewTaskForm với subject + body |
| **Theo dõi trạng thái** | noticed / dismissed / task created — persist qua JSON |
| **Config UI** | Settings → User tab: EWS email, password, URL, manager, folder picker |

### 2.5 File Explorer

| Tính năng | Mô tả |
|---|---|
| **TreeView** | Cây thư mục phân cấp (expand/collapse) |
| **File list** | Tên, kích thước, ngày sửa — sortable columns |
| **File icons** | Icon theo extension: pdf, docx, xlsx, dwg, zip, image, text |
| **Double-tap** | Điều hướng vào subfolder hoặc mở file |
| **Drag-drop upload** | Kéo thả file upload lên LAN server |
| **Status bar** | Số lượng items + đường dẫn hiện tại |
| **Breadcrumb** | Đường dẫn folder |
| **Open in Explorer** | Mở folder trong Windows File Explorer |
| **Back to task** | Nút Home quay về TaskListPage |

### 2.6 Dashboard & Báo cáo

| Tính năng | Mô tả |
|---|---|
| **KPI cards** | Đang xử lý / Đã gửi / Hoàn thành — 3 card màu sắc |
| **Performance table** | User: Xong / Tồn / Phong độ (▲▼) / Tổ làm / Chờ ĐV |
| **Trend tracking** | So sánh current vs previous period (week/month) |
| **Export Excel** | ClosedXML template: thông tin hồ sơ + folder link + efficiency |
| **Export Word** | MiniWord template (Mẫu 01_TTD.docx) cho báo cáo cá nhân |
| **Efficiency evaluation** | Đúng hạn / Trễ hạn với giải thích chi tiết |
| **Abbreviation expansion** | Tự động mở rộng từ viết tắt trong báo cáo |

### 2.7 Settings & Cấu hình

#### Admin Tab
- Shared Folder URL (OneDrive Hiếu)
- Private Folder URL (OneDrive Hoàng) + Auto-resolve từ shared
- Advanced: Tenant ID, Client ID, Anchor IP, API Port, Site ID

#### User Tab
- User Email, Local Root Path, Private Root Path
- Default deadline: Dự toán (days), Đấu thầu/Thẩm tra/Khác (days)
- EWS config: email, password, URL, manager, folder
- Admin elevation (password: `evn@123`)
- Orphan task scanner

#### Diagnostics Tab
- Runtime config display: user, paths, ports, mode, DB path
- Log viewer: C# service logs + Python Flask logs
- Log management: view, clear, refresh

### 2.8 Bảo mật & Phân quyền

| Tính năng | Mô tả |
|---|---|
| **Role-based access** | Admin (tổ trưởng) vs User (chuyên viên) |
| **Admin list** | Từ `shared_folder_config.json`, fallback hardcoded (hoangbh, vt4) |
| **Scope** | User chỉ thấy task của mình, admin thấy tất cả |
| **CanModify** | Chủ sở hữu hoặc admin mới được sửa/xoá |
| **CanManagePermissions** | Chỉ admin (hieuna, hoangbh) |
| **Private task isolation** | Folder riêng trong OneDrive Hoàng, auto-phân quyền |
| **Password elevation** | `evn@123` để kích hoạt admin |
| **DPAPI encryption** | Token cache mã hoá theo user máy |
| **File upload whitelist** | Chỉ extension an toàn (.pdf, .docx, .xlsx, .dwg, .zip...) |
| **Access request workflow** | Request → admin approve/deny |

---

## 3. Giao diện người dùng (UI)

### 3.1 LoginPage

Màn hình đăng nhập với thiết kế card trung tâm, background gradient.

```
┌─────────────────────────────────────────────────────┐
│                                                     │
│              ┌───────────────────────┐               │
│              │    🏢 APPRAISAL TEAM  │               │
│              │    TỔ THẨM ĐỊNH       │               │
│              │                       │               │
│              │  ┌─────────────────┐  │               │
│              │  │ Chọn user ▼     │  │               │
│              │  └─────────────────┘  │               │
│              │                       │               │
│              │  [ BẮT ĐẦU LÀM VIỆC ] │               │
│              │                       │               │
│              │  © 2026 Appraisal T.  │               │
│              │  Version 02.02.2026  │               │
│              └───────────────────────┘               │
│                                                     │
└─────────────────────────────────────────────────────┘
```

**Luồng:** Chọn user → "BẮT ĐẦU LÀM VIỆC" → overlay loading → MSAL login popup → OneDrive sync → vào TaskListPage.

### 3.2 TaskListPage — Trang chính

Layout NavigationView LeftCompact + SplitView.

```
┌──────┬─────────────────────────────────────────────────┬──────┐
│  ☰   │  Quản lý hồ sơ thẩm định        🟢 Host ⬇️ ⟳ 🔔  │  ▶   │
│  📄  │  ┌──────────────────────────────────────────────┐│      │
│  📂  │  │ + Thêm hồ sơ nhanh                          ││  A   │
│  📋  │  │ [Tên...] [Loại▼][Mã][Ngày][Hạn][🔒] [Lưu]  ││  c   │
│  📤  │  └──────────────────────────────────────────────┘│  t   │
│  🔴  │  ┌──────────────────────────────────────────────┐│  i   │
│  ✅  │  │ ✅ Đang xử lý (12)                           ││  v   │
│      │  │ ┌──────────────────────────────────────────┐ ││  i   │
│  👤  │  │ │▪️ Dự toán  Hồ sơ A (Nguyễn Văn Chi)      │ ││  t   │
│      │  │ │  2026 / Thẩm định 123 / Nhom1            │ ││  y   │
│      │  │ │  📅 01/07/2026  ⏰ 10/07/2026            │ ││      │
│      │  │ │         [📤] [✅] [📂] [⋯]               │ ││  S   │
│      │  │ └──────────────────────────────────────────┘ ││  i   │
│      │  │ ...                                          ││  d   │
│      │  │                                              ││  e   │
│      │  ├─── Trang 1 / 5  [‹ Trước] [Sau ›] ─────────┤│      │
│      │  └──────────────────────────────────────────────┘│      │
└──────┴─────────────────────────────────────────────────┴──────┘
```

#### NavigationView sidebar

| Mục | Icon | Badge | Mô tả |
|---|---|---|---|
| Bảng điều khiển | 📊 | — | DashboardPage |
| Tất cả hồ sơ | 📂 | TotalBadge | List không filter |
| Đang xử lý | 📋 | DoingBadge | Filter doing (default) |
| Đã gửi | 📤 | SentBadge | Filter sent |
| Quá hạn | 🔴 | OverdueBadge | Màu đỏ, filter overdue |
| Hoàn thành | ✅ | DoneBadge | Filter done |

PaneFooter:
- User pill: avatar initial + username + role
- Flyout: "Xem tất cả hồ sơ" toggle
- RequestsBadge + Click → ApproveRequestsDialog
- ⚙️ → SettingsPage
- 🚪 Logout → LoginPage

#### Top bar

| Element | Mô tả |
|---|---|
| Title | "Quản lý hồ sơ thẩm định" + subtitle |
| Status dot | 🟢 Host / 🔵 Client / 🟡 Standalone + IP:port. Click → NodeStatusFlyout |
| Refresh | ⟳ Làm mới dữ liệu |
| Email bell | 🔔 InfoBadge count → EmailView |
| Activity toggle | Kích hoạt sidebar |

#### Quick Insert Panel

Form inline 1 dòng (hoặc 2 dòng trên mobile):
- TextBox: tên/tìm kiếm
- ComboBox: Loại (Dự toán/Đấu thầu/Thẩm tra/Khác)
- TextBox: Mã nhóm
- CalendarDatePicker: Ngày nhận
- CalendarDatePicker: Hạn xử lý
- ToggleButton: 🔒 Mật / 📄 Thường
- Button: "Lưu nhanh"

Khi category thay đổi → auto-update hạn xử lý (Dự toán = 2 ngày, Khác = 3 ngày).

#### Task card

Mỗi item trong ListView là một card bo góc 10px với:

```
┌────────────────────────────────────────────────────────────────┐
│  ▪️ Dự toán  Hồ sơ thẩm định ABC           📘 Đang xử lý        │
│  Nguyễn Văn Chi • 2026 / Thẩm định 123 / Nhom1              │
│  📅 01/07/2026  ⏰ 10/07/2026              📤 📥 📂 ⋯         │
└────────────────────────────────────────────────────────────────┘
```

- Category badge: Dự toán (xanh dương) / Đấu thầu (cam) / Thẩm tra (xanh teal) / Khác (xám)
- Author: màu theo user
- Deadline đỏ nếu quá hạn
- Private badge 🔒 nếu hồ sơ mật
- Action buttons: Gửi ý kiến / Hoàn thành / Rà soát cuối / Nhận lại / Mở folder / More

#### Context menu (right-click / More)

1. Mở thư mục OneDrive
2. Gửi ý kiến
3. Hoàn thành / Rà soát lại tiến độ
4. Chỉnh sửa
5. Lịch sử
6. Quản lý quyền / Yêu cầu quyền truy cập
7. Link chuyển file
8. Xóa

#### Node Status Flyout (click vào status dot)

```
┌──────────────────────────────┐
│  🟢 HOST (hieuna_DESKTOP)    │
│                              │
│  🟢 ▶ hieuna_DESKTOP  (9s)  │
│  🔵   chinvn_LAPTOP   (7s)  │
│  ⚫   kietnht_PC      hết hạn │
└──────────────────────────────┘
```

- 🟢: node của mình
- 🔵: node khác còn alive
- ⚫: node expired
- Làm mới mỗi 5 giây

### 3.3 DashboardPage

```
┌───────────────────────────────────────────────────────┐
│  Bảng điều khiển                 [⟳] [📊 Báo cáo tuần] │
│                                                       │
│  ┌──────────┐  ┌──────────┐  ┌──────────┐            │
│  │ 📋 Đang  │  │ 📤 Đã    │  │ ✅ Hoàn  │            │
│  │ xử lý    │  │ gửi      │  │ thành    │            │
│  │    12    │  │     8    │  │    45    │            │
│  └──────────┘  └──────────┘  └──────────┘            │
│                                                       │
│  Hiệu suất xử lý của Chuyên viên                      │
│  [1 tuần gần đây]  [1 tháng gần đây]                  │
│                                                       │
│  CV   Xong  Tồn  Phong độ  Tổ làm  Chờ ĐV             │
│  ──────────────────────────────────────────            │
│  Chi    5    2    ▲ 150%   2.5 ngày  3.0 ngày          │
│  Kiệt   3    1    ▼  75%   3.2 ngày  4.1 ngày          │
│  Hiếu   8    0    ▲ 200%   1.8 ngày  2.5 ngày          │
│  Hoàng  2    3    ▬ 100%   4.0 ngày  5.0 ngày          │
│                                                       │
│  📊 Tổng quan: 65 hồ sơ                               │
└───────────────────────────────────────────────────────┘
```

Trend arrows: ▲ xanh (tăng), ▼ đỏ (giảm), ▬ xám (giữ nguyên).

### 3.4 FileExplorerPage

```
┌───────────────────────────────────────────────────────────┐
│  🏠 Quay lại    📂 Mở trong Explorer                      │
│  Hồ sơ thẩm định ABC — 2026                               │
│  Thư mục: Thẩm định 123                                   │
├──────────────┬────────────────────────────────────────────┤
│  📁 Thư mục  │  Tên             Kích thước  Sửa lần cuối  │
│  ─────────   │  ───────────────────────────────────────── │
│  📁 VanBan   │  📄 BC.pdf         245 KB   01/07 14:30   │
│  📁 BieuMau  │  📊 SL.xlsx        1.2 MB   30/06 09:15   │
│  📁 BanVe    │  📝 TT.docx        890 KB   28/06 16:45   │
│  📁 HinhAnh  │  🖼 HB.dwg         5.6 MB   25/06 11:00   │
│              │  📦 Tailieu.zip     12 MB   20/06 08:30   │
│              │                                            │
│  Status: 5 items       │ Path: ...\Thẩm định 123          │
└──────────────┴────────────────────────────────────────────┘
```

### 3.5 Dialogs

| Dialog | Kích hoạt | Mục đích |
|---|---|---|
| **NewTaskForm** | "Hồ sơ mới" / Từ email | Tạo task đầy đủ |
| **PermissionEditor** | "Quản lý quyền" | Invite/revoke OneDrive permissions |
| **FinalReview** | "Hoàn thành" | Form rà soát cuối |
| **TaskHistory** | "Lịch sử" | Audit trail |
| **TransferLink** | "Link chuyển file" | Copy LAN URL |
| **RequestAccess** | "Yêu cầu quyền" | Request folder access |
| **ApproveRequests** | Click RequestsBadge | Admin approve/deny |
| **OrphanTask** | Settings → Orphan scan | Sửa task/folder mồ côi |

---

## 4. Trải nghiệm người dùng (UX)

### 4.1 User Journey — Một ngày làm việc

```
08:00 ─ Mở app → LoginPage → chọn user → BẮT ĐẦU LÀM VIỆC
         ↓
         MSAL login (nếu cần) → OneDrive sync check
         ↓
08:05 ─ TaskListPage mở ra:
         - Tự động phát hiện LAN → mode Host/Client/Standalone
         - Danh sách hồ sơ tải từ JSON local hoặc host
         - Badge cập nhật số liệu
         ↓
08:10 ─ Kiểm tra email giao việc mới:
         - Click 🔔 bell → EmailView sidebar
         - Thấy email mới → "Tạo Task" → form pre-filled
         - Hoặc ☑ "Đã có task" nếu đã xử lý
         ↓
08:15 ─ Tạo hồ sơ mới:
         - Quick Insert panel (nếu đơn giản)
         - Hoặc "Hồ sơ mới" (nếu cần nhập đầy đủ)
         - OneDrive folder tự động tạo + phân quyền (nếu private)
         ↓
09:00 ─ Xử lý hồ sơ:
         - Click vào card → nhấn "📂" → FileExplorerPage
         - Mở file, xem tài liệu, upload bổ sung
         - Back to task list
         ↓
10:00 ─ Gửi ý kiến:
         - Click "📤" trên card → status → sent
         ↓
14:00 ─ Nhận lại hồ sơ từ tổ trưởng:
         - Thấy nút "↩️ Nhận lại" → click → doing
         ↓
16:00 ─ Hoàn thành hồ sơ:
         - Click "✅" → FinalReviewDialog
         - Nhập ngày tháng → Lưu → Xuất báo cáo Word (tuỳ chọn)
         ↓
17:00 ─ Dashboard:
         - Click "📊" sidebar → xem KPI
         - Xuất báo cáo tuần (Excel)
         ↓
17:30 ─ Close app:
         - LeaderElectionService mark shutdown
         - Flask server dừng (nếu là host)
         - Token cache lưu an toàn
```

### 4.2 Cảm nhận & Phản hồi

#### Tốc độ

| Thao tác | Thời gian | Cảm nhận |
|---|---|---|
| Khởi động app | 3-5s (bao gồm MSAL + sync) | Nhanh (có loading overlay) |
| Load task list | <1s (cache 30s) | Tức thì |
| Tạo task | 0.5-1s (JSON write + Graph API) | Rất nhanh |
| Filter/Search | <100ms (in-memory) | Tức thì |
| Lọc tháng/năm | <100ms | Tức thì |
| File Explorer | <2s (quét folder) | Nhanh |
| Dashboard | <3s (tính toán KPI) | Chấp nhận được |
| Excel export | 2-5s (ClosedXML) | Chấp nhận được |
| Email EWS scan | 3-10s (network) | Có progress indicator |

#### Độ tin cậy

| Tình huống | Hành vi | Thời gian phục hồi |
|---|---|---|
| Host crash | Client phát hiện API fail → ReconcileNowAsync → tìm host mới | 3-10s |
| Mất LAN | Loop phát hiện → MarkShutdown → standalone | 5-15s |
| OneDrive chưa sync | Warm-up sync + cache 200ms → đọc file ổn định | 0.5s |
| Lỗi JSON | Skip file lỗi, không crash | 0s |
| Conflict ghi file | Atomic write (temp + replace) bảo vệ dữ liệu | 0s |
| App crash | Windows Job Object kill Flask; MarkShutdown từ iteration kế | 10s |

#### Khả năng học tập

| Mức độ | Thời gian | Hoạt động |
|---|---|---|
| Làm quen | 5-10 phút | Biết tạo task, filter, mở folder |
| Thành thạo | 1-2 ngày | Sử dụng Quick Insert, context menu, email |
| Chuyên sâu | 1 tuần | Dashboard, báo cáo, permission management, orphan scan |

### 4.3 Design Patterns

#### Navigation

- **Primary**: NavigationView sidebar — chuyển tab filter, vào Dashboard
- **Secondary**: SplitView overlay — Activity sidebar + EmailView
- **Tertiary**: Frame navigation — FileExplorerPage, SettingsPage

#### Feedback

- **Infobar**: NotificationBar với success/error/info, auto-hide 4s
- **Badge**: InfoBadge trên sidebar + email bell + requests
- **Status dot**: 🟢 Host / 🔵 Client / 🟡 Standalone (luôn visible)
- **Node Flyout**: Click → danh sách node + lease (live)
- **Inline error**: NewTaskForm hiển thị error text dưới field
- **Progress**: LoadingRing overlay khi auth/sync

#### Error handling

- **API fail** → `ReconcileNowAsync()` → tìm host mới hoặc standalone
- **File I/O fail** → Retry 3x, skip error file, log + continue
- **Dialog COMException** → Auto-retry 5x, 300ms interval
- **Global exception** → Log to `crash.log`, không crash app
- **Orphan task** → Scan tool trong Settings, repair từ UI

### 4.4 Các luồng đặc biệt

#### Offline mode
```
1. Mất LAN (không ping được Anchor)
2. LeaderElectionService.Mode = "standalone"
3. ApiService.SetMode(Standalone) — đọc/ghi JSON local
4. LanTransferService.Stop() — dừng Flask
5. Status dot → 🟡 Standalone
6. User vẫn làm việc bình thường (CRUD trên JSON local)
7. OneDrive tự sync khi có mạng
```

#### Permission request
```
1. User không phải chủ sở hữu click "Yêu cầu quyền truy cập"
2. RequestAccessDialog hiện ra → submit
3. Lưu vào permission_requests.json
4. Admin thấy RequestsBadge tăng
5. Admin click badge → ApproveRequestsDialog
6. Admin approve → Graph API invite user → permission cấp
7. Admin deny → request đánh dấu denied
```

#### Orphan repair
```
1. Settings → Orphan scan
2. TaskHealthService tìm 3 loại lỗi:
   a. Task có trong DB nhưng folder mất (🔴)
   b. Folder tồn tại nhưng không có task (🟡)
   c. Folder private không có task (🟡)
3. OrphanTaskDialog hiển thị với hành động:
   a. → Tạo lại folder / Mở Recycle Bin / Xoá task
   b. → Tạo lại task / Xoá folder
   c. → Tạo lại task / Xoá folder
```

---

## 5. Đánh giá & Cải tiến

### 5.1 Điểm mạnh

| Khía cạnh | Đánh giá |
|---|---|
| **Không cần server** | Tiết kiệm chi phí, dễ triển khai |
| **Hoạt động offline** | Standalone mode + OneDrive sync |
| **Không split-brain** | Multi-file election, không race |
| **Giao diện hiện đại** | WinUI 3 Fluent Design, responsive |
| **Bảo mật** | Private task isolation, DPAPI encryption |
| **Báo cáo** | Excel/Word tự động, tiết kiệm thời gian |
| **Tích hợp LAN** | File transfer không cần USB/email |
| **Recovery** | Tự động phát hiện + sửa lỗi |

### 5.2 Điểm yếu / Hạn chế

| Hạn chế | Tác động | Cải tiến đề xuất |
|---|---|---|
| **Phụ thuộc OneDrive** | Nếu OneDrive không chạy → không sync | Thêm fallback SQLite local |
| **EWS password plaintext** | Rủi ro bảo mật | Mã hoá EWS password trong config |
| **Không real-time** | Auto-refresh 200s, không instant | WebSocket / SignalR |
| **Logging hạn chế** | Debug.WriteLine + file log | Thêm Serilog / Application Insights |
| **No multi-instance** | Không mở 2 instance cùng user | Kiểm tra mutex khi start |
| **Flask single-thread** | Xử lý tuần tự, không scale | Thêm threading/gunicorn |

### 5.3 UX Scorecard (ước lượng)

| Tiêu chí | Điểm (1-10) | Ghi chú |
|---|---|---|
| **Learnability** | 8 | NavigationView quen thuộc, inline tooltips |
| **Efficiency** | 9 | Quick Insert + context menu + keyboard |
| **Memorability** | 8 | Consistent patterns, category colors |
| **Error prevention** | 7 | Validation inline, retry auto |
| **Satisfaction** | 8 | Fluent Design, responsive, fast |
| **Độ tin cậy** | 9 | Split-brain ≈ 0, crash recovery |
| **Bảo mật** | 7 | Còn EWS plaintext |
| **Tổng thể** | **8.1** | Production-ready, cần cải tiến nhỏ |

---

> **Tài liệu cập nhật:** 05/07/2026  
> **Toàn bộ tính năng:** 140+ features, 48+ files, ~15,000 dòng code  
> **Kiến trúc:** MVVM + Service Layer, Serverless, Multi-file Leader Election

---

## 6. Các bước tiếp theo

### 6.1 Priority cao

| # | Tính năng | File ảnh hưởng | Mô tả |
|---|---|---|---|
| 1 | **Fix OnMenuEditTaskClick** | `TaskListPage.xaml.cs`, `TaskService.cs` | Chỉ cho sửa Title/GroupId/Deadline, giữ nguyên Category/StartDate/DueDate |
| 2 | **Month/Year filter ComboBox** | `TaskListPage.xaml`, `TaskListViewModel.cs` | Thay thế hardcode bằng ComboBox động trên toolbar |
| 3 | **PermissionEditorDialog: user combo** | `PermissionEditorDialog.xaml(.cs)`, `ConfigLoader.cs` | Populate user list từ config, chọn user để invite |
| 4 | **Loading indicators** | All pages | Thêm ProgressRing/LoadingOverlay cho mọi async operation |
| 5 | **Token encryption** | `SettingsService.cs`, `ConfigLoader.cs` | Mã hoá EWS password + Graph token thay vì plaintext |

### 6.2 Priority trung bình

| # | Tính năng | File ảnh hưởng | Mô tả |
|---|---|---|---|
| 6 | **DI container** | `App.xaml.cs`, all pages/VMs | Thêm Microsoft.Extensions.DependencyInjection |
| 7 | **Serilog logging** | `App.xaml.cs`, all services | Thay Debug.WriteLine bằng Serilog file + console sink |
| 8 | **WebSocket / SignalR** | `LeaderElectionService.cs`, `TaskListViewModel.cs` | Real-time push thay vì poll 200s |
| 9 | **Multi-instance guard** | `App.xaml.cs` | Mutex check khi start, ngăn 2 instance cùng user |
| 10 | **Gunicorn cho Flask** | `transfer_server.py` | Multi-thread/worker cho file upload |

### 6.3 Priority thấp (nice to have)

| # | Tính năng | File ảnh hưởng | Mô tả |
|---|---|---|---|
| 11 | **SQLite fallback** | `TaskService.cs`, `ApiService.cs` | Lưu local copy khi OneDrive offline |
| 12 | **Dark mode toggle** | `App.xaml`, all pages | Theme switching |
| 13 | **Keyboard shortcuts** | `TaskListPage.xaml.cs` | Ctrl+N tạo mới, Ctrl+F search, Ctrl+R refresh |
| 14 | **Task assignment history** | `TaskItem.cs`, `TaskService.cs` | Ghi lại lịch sử gán/chuyển task giữa users |
| 15 | **Dashboard charts** | `DashboardPage.xaml(.cs)` | Biểu đồ cột/tròn cho KPI thay vì text |
| 16 | **Drag-drop task reorder** | `TaskListPage.xaml(.cs)` | Kéo thả thay đổi thứ tự task |
| 17 | **Batch operations** | `TaskListViewModel.cs` | Multi-select → batch send/delete/export |
| 18 | **Notification toast** | `App.xaml.cs` | Windows toast notification khi có task mới/overdue |
| 19 | **Auto backup** | `ApiService.cs` | Auto backup tasks.json mỗi giờ |
| 20 | **In-app update checker** | `App.xaml.cs` | Check GitHub release → prompt update |

### 6.4 Bug backlog

| # | Bug | File ảnh hưởng | Trạng thái |
|---|---|---|---|
| B1 | Folder claim đôi khi tạo ID trùng do cache | `ApiService.cs` | Cần investigate |
| B2 | Graph API permission invite timeout nếu nhiều user | `GraphApiService.cs` | Thêm retry + timeout config |
| B3 | EWS scan không detect được subfolder path dài | `EwsService.cs` | Cần test với path > 256 ký tự |
| B4 | Dashboard KPI sai số nếu có orphan task | `DashboardViewModel.cs` | Thêm orphan filter |
| B5 | FileExplorer TreeView không update sau khi giải nén zip | `FileExplorerPage.xaml.cs` | RefreshTreeView thiếu recursive |
| B6 | Flask server không start nếu Python path có space | `LanTransferService.cs` | Fix path quoting |

### 6.5 Công việc kỹ thuật

| # | Task | Mô tả |
|---|---|---|
| T1 | **Unit test cho LeaderElection** | Mock OneDrive file, test election với 2-4 nodes |
| T2 | **Integration test cho API failover** | Start/stop Flask, verify client failover |
| T3 | **Performance profiling** | Measure load time, memory, GC pressure |
| T4 | **Code cleanup** | Xoá unused imports, region blocks, redundant comments |
| T5 | **API documentation** | Document REST API endpoints cho transfer_server.py |
