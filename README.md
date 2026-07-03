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

## 2. Giao thức Mạng LAN Anchor Protocol (LAP) & Cơ chế Bầu cử

Để phối hợp hoạt động của các thành viên trong Tổ Thẩm định mà không cần đầu tư và cài đặt hệ quản trị cơ sở dữ liệu trung tâm (như SQL Server), ứng dụng sử dụng giao thức tự phát triển **LAN Anchor Protocol (LAP)** kết hợp bầu cử động:

```mermaid
sequenceDiagram
    participant App as Máy trạm khởi động
    participant Anchor as Máy in (Anchor IP)
    participant Registry as leader_registry.json (OneDrive)
    participant Host as Máy Host hiện tại
    
    App->>Anchor: Ping Anchor IP (Timeout 2s)
    alt Ping thất bại
        App->>App: Kích hoạt Standalone Mode (Offline)
    else Ping thành công
        App->>Registry: Đọc trạng thái Registry
        alt Trạng thái active & Host alive
            App->>Host: Ping HTTP /api/ping
            Host-->>App: Phản hồi OK
            App->>App: Kích hoạt Client Mode
        else Trạng thái shutdown / Host chết
            App->>Registry: Đăng ký ứng cử (electing) + Chờ OneDrive sync & Jitter
            alt Không có tranh chấp / Ưu tiên cao hơn
                App->>Registry: Ghi đè trạng thái 'active' (Leader)
                App->>App: Khởi động Flask Server -> Kích hoạt Host Mode
            else Có máy ưu tiên cao hơn
                App->>App: Nhường quyền và chuyển sang Client Mode
            end
        end
    end
```

### Các Đặc điểm Kỹ thuật của LAP:
* **Anchor Node (Máy in IP tĩnh)**: Mặc định ping tới IP máy in `10.156.42.201` (cấu hình trong `config.json`) với timeout 2 giây để kiểm tra xem máy trạm có đang ở cơ quan hay không.
* **Bầu cử Leader tránh xung đột (Jitter & Priority Election)**:
  - Khi bắt đầu ứng cử, máy trạm ghi trạng thái `"electing"` kèm thông tin của mình vào `leader_registry.json` trên thư mục OneDrive.
  - Ứng dụng tạm dừng một khoảng thời gian ngẫu nhiên (Jitter từ 2 đến 5 giây) để đợi OneDrive đồng bộ, sau đó đọc lại registry.
  - Nếu phát hiện tranh chấp (nhiều máy cùng muốn lên Host), hệ thống áp dụng thuật toán Bully thu nhỏ để so sánh độ ưu tiên của người dùng (`hieuna` > `chinvn` > `hoangbh` > `kietnht`) hoặc so sánh chuỗi IP để phân định thắng thua, máy thua sẽ tự động nhường quyền.
* **Bàn giao máy kế nhiệm (Designated Successor)**:
  - Máy Host theo dõi danh sách Client online thông qua Header HTTP `X-User-Name` và `X-User-IP` của mỗi request (Peer Tracking), ghi nhận thời gian tương tác cuối cùng (`last_seen`).
  - Khi người dùng trên máy Host thực hiện tắt ứng dụng một cách bình thường, hệ thống tự động tìm Client hoạt động gần nhất để chỉ định làm người kế nhiệm (`NextHostIp`), ghi trạng thái `"shutdown"` vào registry và tắt Flask server. Máy kế nhiệm khi phát hiện sự kiện này sẽ tự động chuyển đổi thành Host mới mà không cần bầu cử lại từ đầu.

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
  ├── Helpers/                # Các bộ chuyển đổi (Converters) và lớp hỗ trợ kỹ thuật (PeerTracker, CategoryColor...)
  ├── Models/                 # Thực thể dữ liệu chính (TaskItem, LeaderRegistry, ActivityModel, OrphanTaskInfo...)
  ├── Services/               # Các dịch vụ nghiệp vụ (Core Services):
  │     ├── ApiService.cs            - Điều phối CRUD dữ liệu theo 3 chế độ (Host/Client/Standalone)
  │     ├── TaskService.cs           - Xử lý nghiệp vụ chính, lọc hồ sơ, phân quyền Graph API
  │     ├── LeaderElectionService.cs - Ping Anchor IP, thực hiện bầu cử Leader và kế nhiệm (LAP)
  │     ├── LanTransferService.cs    - Khởi chạy và quản lý vòng đời Flask Server qua Windows Job Object
  │     ├── GraphApiService.cs       - Giao tiếp MSAL, phân giải Drive ID từ URL OneDrive và phân quyền Cloud
  │     ├── FolderService.cs         - Xác định đường dẫn cục bộ và điều khiển Explorer.exe mở thư mục
  │     ├── TaskHealthService.cs     - Kiểm tra và phát hiện hồ sơ mồ côi hoặc thiếu thư mục vật lý
  │     └── SettingsService.cs       - Lưu trữ và đồng bộ hóa cấu hình người dùng cục bộ
  ├── ViewModels/             # Các lớp liên kết dữ liệu giao diện (TaskListViewModel, RecentActivityViewModel)
  ├── Views/                  # Giao diện XAML và Code-Behind (.xaml.cs) cho các trang và hộp thoại
  ├── transfer_server.py      # Flask LAN API Server phục vụ truyền file và API CRUD từ máy trạm Client
  ├── config.json             # File cấu hình phân hệ người dùng, IP Anchor, email và đường dẫn gốc OneDrive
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
