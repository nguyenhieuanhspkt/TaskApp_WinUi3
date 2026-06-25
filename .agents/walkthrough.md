# Walkthrough - Tự động hóa Thư mục & Thắt chặt Phân quyền OneDrive

Tài liệu này tổng hợp toàn bộ các thay đổi và hướng dẫn kiểm thử sau khi hoàn thành tích hợp tính năng **Tự động tạo thư mục công việc**, **Phân quyền bảo mật cục bộ (Permission Hardening)**, **Đổi tên lưu trữ khi xóa (Archive on Delete)**, **Tìm kiếm liên kết xin cấp quyền** và **Lưu trữ CSDL cục bộ bằng tệp JSON trên OneDrive** thông qua Microsoft Graph API.

---

## 1. Các thay đổi đã thực hiện

### A. Cấu trúc CSDL Cục bộ qua tệp JSON (tasks.json và tasks_legacy.json)
* **[ApiService.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Services/ApiService.cs)**:
  * Loại bỏ hoàn toàn tất cả các logic nghiệp vụ tương tác với SharePoint Lists/Microsoft Lists để tránh rắc rối phân quyền và phụ thuộc IT Admin.
  * Thiết lập CSDL Cấu trúc chạy trực tiếp offline-first trên OneDrive:
    * `GetTasksAsync`: Đọc và giải tuần tự hóa từ file `tasks.json` và `tasks_legacy.json` ở thư mục OneDrive tương ứng với từng năm.
    * `CreateTaskAsync`: Tính toán `nextId` lớn nhất của năm hiện hành chỉ dựa trên các active tasks hiện tại (đảm bảo khi chuyển giao sang Admin mới thì số ID tự động reset về 1), sau đó lưu dữ liệu cập nhật xuống file `tasks.json` cục bộ.
    * `UpdateTaskAsync` / `DeleteTaskAsync`: Cập nhật trạng thái hoặc xóa dòng dữ liệu ra khỏi file `tasks.json` cục bộ tương ứng trên ổ đĩa. Các chỉnh sửa này sẽ được OneDrive Client tự động đồng bộ lên Cloud để chia sẻ với các chuyên viên khác.

### B. Bổ sung các phương thức tương tác Graph API
* **[GraphApiService.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Services/GraphApiService.cs)**:
  * Hạ cấp Scope từ `Files.ReadWrite.All` xuống còn **`Files.ReadWrite`** (không có `.All`) và loại bỏ hoàn toàn `Sites.ReadWrite.All` để loại bỏ triệt để lỗi chặn đòi hỏi IT Admin Approval của EVN IT. Quyền `Files.ReadWrite` là quyền cá nhân cơ bản nên chuyên viên có thể tự đồng ý đăng nhập bình thường.
  * `GetYearFolderIdAsync`: Phân giải ID của thư mục cha tương ứng với năm (ví dụ: `Năm 2026`).
  * `CreateCloudFolderAsync`: Tạo thư mục con mới trên Cloud dưới thư mục năm.
  * `InviteUserToFolderAsync`: Gửi lời mời chia sẻ trực tiếp (quyền đọc/ghi) tới email cụ thể. Việc gán quyền tường minh này sẽ kích hoạt cơ chế ngắt thừa kế quyền (Break Inheritance) của OneDrive.
  * `GetFolderPermissionsAsync`: Quét toàn bộ danh sách phân quyền (Permission ID và Email đối tượng) hiện có trên thư mục.
  * `DeleteFolderPermissionAsync`: Thu hồi quyền cụ thể của một đối tượng bằng cách xóa mã quyền của họ.
  * `FindFolderIdByNameAsync`: Tìm ID của một thư mục con theo tên chính xác dưới thư mục năm.
  * `RenameCloudFolderAsync`: Gửi yêu cầu `PATCH` để đổi tên thư mục trên Cloud.
  * `GetFolderOwnerEmailAsync` / `GetDriveOwnerEmailAsync`: Phân giải động email của Trưởng phòng/Admin (chủ sở hữu OneDrive/thư mục dùng chung) mà không cần cấu hình tĩnh.

### C. Logic nghiệp vụ thư mục trong ApiService
* **[ApiService.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Services/ApiService.cs)**:
  * Viết hàm `CreateAndSecureFolderAsync(string folderName, int year)`:
    1. Tự động lấy token silent và tìm thư mục `Năm {year}`. 
    2. **Tự động khởi tạo thư mục Năm:** Nếu thư mục `Năm {year}` chưa tồn tại (trường hợp bàn giao mới hoàn toàn), App sẽ tự động tạo thư mục `Năm {year}` dưới thư mục gốc OneDrive trước khi tạo thư mục con.
    3. Tạo thư mục công việc mới.
    4. Tự động phân giải email của Admin từ thông tin sở hữu Drive/Thư mục chung.
    5. Gửi lời mời tới Creator (`UserSettings.UserEmail`) và Admin để thiết lập quyền truy cập cứng.
    6. Quét danh sách quyền và thu hồi (Revoke) tất cả các quyền của các chuyên viên khác ngoài Creator và Admin.
  * Viết hàm `RenameFolderOnDeleteAsync(string folderName, int year)`:
    1. Tìm ID của thư mục con theo tên trong thư mục `Năm {year}`.
    2. Nếu tìm thấy, thực hiện PATCH đổi tên thư mục sang tên mới có hậu tố `_đã xóa` (ví dụ: `Thẩm định 1_hoangbh_đã xóa`).

### D. Đồng bộ với ViewModels & Cập nhật View
* **[TaskListViewModel.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/ViewModels/TaskListViewModel.cs)**:
  * Expose `ApiService` thông qua thuộc tính public để View dễ dàng gọi.
  * Cập nhật `DeleteTaskAsync`: Khi xóa thành công dòng dữ liệu trong CSDL JSON cục bộ, gọi `RenameFolderOnDeleteAsync` để đồng bộ đổi tên thư mục tương ứng trên OneDrive Cloud.
* **[TaskListPage.xaml.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Views/TaskListPage.xaml.cs)**:
  * Cập nhật `OnCreateNewTaskClick`:
    1. Quét danh sách công việc hiện tại, lọc theo năm hiện hành, lấy ID lớn nhất cộng thêm 1 làm số liên tục `nextId`.
    2. Điền sẵn Mã nhóm/Thư mục có định dạng chuẩn hóa: `Thẩm định {nextId}_{username.ToLower()}_v2` (sử dụng hậu tố `_v2` để tránh tuyệt đối việc trùng tên thư mục với kịch bản cũ khi reset ID về 1).
    3. Khi nhấn lưu: Gọi `CreateAndSecureFolderAsync` trước. Nếu thành công (thư mục được tạo và khóa quyền ổn định), mới tiến hành lưu task mới vào file `tasks.json` cục bộ. Nếu thất bại, báo lỗi hiển thị hộp thoại và giữ nguyên form.

### E. Tích hợp tính năng Tìm kiếm liên kết (Shared Search for Access Request)
* **[TaskListPage.xaml](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Views/TaskListPage.xaml)**:
  * Thêm thuộc tính `x:Name="SearchBox"` và đăng ký sự kiện `TextChanged="OnSearchTextChanged"` vào `AutoSuggestBox` tìm kiếm trên giao diện.
* **[TaskListPage.xaml.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Views/TaskListPage.xaml.cs)**:
  * Triển khai hàm sự kiện `OnSearchTextChanged` để chuyển nội dung từ khóa sang ViewModel xử lý tức thì.
* **[TaskListViewModel.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/ViewModels/TaskListViewModel.cs)**:
  * Triển khai hàm `SearchTasks(string query)` và hàm lọc hợp nhất `FilterAndSearchTasks()`.
  * **Cơ chế hoạt động:** 
    * Khi ô tìm kiếm để trống (mặc định), chuyên viên thông thường chỉ thấy task của chính mình.
    * Khi nhập từ khóa tìm kiếm (như tiêu đề, mã hồ sơ hoặc tên chuyên viên khác), ứng dụng sẽ mở rộng phạm vi và cho phép tìm kiếm trên toàn bộ cơ sở dữ liệu `AllTasks` (bao gồm cả dữ liệu lịch sử trong `tasks_legacy.json`). Điều này giúp chuyên viên có thể tìm thấy đầu mục công việc của người khác để làm cơ sở gửi yêu cầu xin cấp quyền truy cập khi cần thiết.
    * Admin (Trưởng phòng) luôn nhìn thấy tất cả các task ở mọi chế độ lọc và tìm kiếm.

### F. Loại bỏ hoàn toàn và ẩn cấu hình SharePoint & Tự động điền Client ID
* **[SettingsPage.xaml](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Views/SettingsPage.xaml)** & **[SettingsPage.xaml.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Views/SettingsPage.xaml.cs)**:
  * Ẩn hoàn toàn các cấu hình kỹ thuật bao gồm: `SharePoint Site ID`, `SharePoint List ID` và `Tên List Database trên Cloud` khỏi tầm nhìn của Admin bằng cách đặt `Visibility="Collapsed"`.
  * **Loại bỏ logic lỗi thời:** Xóa bỏ hoàn toàn việc phân giải SharePoint Site ID và tự động tạo mới/tìm kiếm List `TaskApp_Database` trong các luồng lưu cấu hình và luồng bấm Đăng nhập/Test Connection. Việc này giúp chuyên viên thường không có quyền quản trị SharePoint vẫn đăng nhập và sử dụng hệ thống bình thường qua OneDrive cá nhân mà không gặp các lỗi quyền hạn (`Forbidden`, `accessDenied`).
  * **Tự động điền mặc định Client ID và Tenant ID:** Thiết lập tự động điền sẵn các mã định danh ứng dụng mặc định trong [SettingsService.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Services/SettingsService.cs). Chuyên viên khi mở App trên máy mới chỉ cần nhập Link chia sẻ OneDrive và Email cá nhân của họ; Client ID và Tenant ID đã có sẵn mặc định dưới nền (hoặc tự động áp dụng nếu để trống), giúp tối giản hóa trải nghiệm người dùng.
  * **Tự động hóa hoàn toàn từ màn hình Welcome (Login Screen):** Khi chuyên viên chọn tên tài khoản của họ (ví dụ: `Chinvn`, `Hoangbh`, `Kietnht`) và bấm nút **Bắt đầu làm việc**, App sẽ tự động truy vấn cấu hình email và đường dẫn cục bộ từ [config.json](file:///d:/TaskApp_kiet/TaskApp_WinUi3/config.json) rồi cập nhật thẳng vào Settings cache, sau đó thực hiện gọi popup đăng nhập MSAL để nhận Token ủy quyền (Delegate Token) và chạy quét đồng bộ tức thì. Người dùng hoàn toàn không cần phải mở trang Cài đặt cấu hình thủ công nữa.
  * **Tự động hóa chuyển giao Tổ trưởng (SharedFolderUrl):** Bổ sung thuộc tính `"SharedFolderUrl"` vào [config.json](file:///d:/TaskApp_kiet/TaskApp_WinUi3/config.json). Khi Tổ trưởng mới nhận nhiệm vụ, họ chỉ cần tạo thư mục Tổ Thẩm định mới trên OneDrive của mình và cập nhật liên kết chia sẻ (URL) này vào file `config.json`. Khi các chuyên viên mở App và nhấn bắt đầu làm việc, App sẽ tự động phát hiện URL thay đổi, ghi đè vào cache cấu hình và phân giải lại Drive ID/Folder ID mới hoàn toàn tự động ở chế độ nền. Không yêu cầu bất cứ chuyên viên nào phải tự cấu hình lại bằng tay.
  * **Tối giản hóa trang Cài đặt (Settings Page UI):**
    * **Admin tab:** Di chuyển `Client ID` xuống nhóm "Cấu hình nâng cao" (Expander). Màn hình chính của cài đặt hệ thống giờ đây chỉ hiển thị duy nhất **1 ô nhập liệu** là OneDrive Folder URL.
    * **User tab:** Thêm thông tin chỉ dẫn trực quan báo cho chuyên viên biết rằng email và đường dẫn đã được tự động đồng bộ từ hệ thống. Họ chỉ cần thay đổi đường dẫn nếu muốn lưu OneDrive ở ổ đĩa khác. Tránh sự bối rối khi cấu hình thủ công.

### G. Khung thông tin người dùng và Đăng xuất (User Info & Logout UI)
* **[TaskListPage.xaml](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Views/TaskListPage.xaml)**:
  * Thiết kế khung thông tin User Profile Pill ở góc trên bên phải hiển thị Avatar với chữ cái đầu của Username, tên tài khoản đăng nhập hiện tại và vai trò tương ứng (Trưởng phòng (Admin) hoặc Chuyên viên).
  * Bổ sung nút Đăng xuất (Logout) màu đỏ để xóa tài khoản đăng nhập hiện tại và quay về màn hình Login để dễ dàng chuyển đổi vai trò.

---

## 2. Kết quả Biên dịch (Compilation Results)

Dự án đã được biên dịch thành công bằng lệnh `dotnet build`:
* **Kết quả:** **Build Succeeded**
* **Cảnh báo:** **0 Warning(s)**
* **Lỗi:** **0 Error(s)**

---

## 3. Hướng dẫn Kiểm thử Thủ công (Manual Verification)

Bác vui lòng chạy ứng dụng và thực hiện các kịch bản kiểm thử phân quyền sau:

### Kịch bản 1: Tạo mới & Khóa quyền thư mục tự động
1. Đăng nhập ứng dụng bằng một tài khoản chuyên viên (ví dụ: `Hoangbh` hoặc `hieuna_3`).
2. Bấm nút **Tạo mới hồ sơ**.
3. Xác nhận ô Mã nhóm được điền sẵn số tiếp theo liên tục (ví dụ: `Thẩm định 1_hoangbh_v2` hoặc `Thẩm định 55_hieuna_3_v2`).
4. Nhập Tiêu đề và bấm **Lưu hồ sơ**.
5. Xác nhận hồ sơ lưu thành công và xuất hiện trên danh sách ứng dụng, đồng thời ghi đè dữ liệu xuống file `tasks.json` cục bộ của năm đó.
6. Kiểm tra trên OneDrive Web (phần **Manage Access**):
   * Xác nhận thư mục con đã được tạo thành công dưới thư mục năm tương ứng.
   * Xác nhận **chỉ có Bác (Admin)** và **chuyên viên tạo hồ sơ** có quyền truy cập (Đọc/Ghi). Quyền của các chuyên viên khác (An, Minh, Kiet, Chi,...) đã được tự động loại bỏ hoàn toàn, không đồng bộ về máy tính của họ.

### Kịch bản 2: Lưu trữ thư mục (Rename) khi xóa hồ sơ
1. Chọn một hồ sơ thẩm định trong danh sách -> Click chuột phải chọn **Xóa**.
2. Xác nhận hộp thoại cảnh báo hiển thị -> Chọn xác nhận xóa.
3. Xác nhận hồ sơ đã biến mất khỏi bảng danh sách ứng dụng và bị xóa khỏi file `tasks.json` cục bộ.
4. Kiểm tra trên OneDrive Web:
   * Xác nhận thư mục công việc của hồ sơ đó **không bị xóa** để bảo vệ dữ liệu.
   * Xác nhận thư mục đã được tự động đổi tên thành công bằng cách thêm hậu tố `_đã xóa` (ví dụ: `Thẩm định 1_hoangbh_v2_đã xóa`).

### Kịch bản 3: Kịch bản tìm kiếm liên kết (Tìm hồ sơ của người khác)
1. Đăng nhập bằng tài khoản chuyên viên A (ví dụ: `Hoangbh`).
2. Mặc định trên danh sách chỉ hiển thị các hồ sơ do A tạo trong file `tasks.json` hiện hành.
3. Nhập vào ô tìm kiếm từ khóa có liên quan đến hồ sơ của chuyên viên B hoặc dữ liệu cũ (ví dụ: gõ tên hồ sơ của B hoặc gõ tên hồ sơ thời Hiếu Admin cũ).
4. Xác nhận danh sách hiển thị đúng đầu mục hồ sơ (bao gồm cả dữ liệu cũ trong `tasks_legacy.json` nếu có).
5. Lúc này chuyên viên A có thể xem thông tin hồ sơ và thực hiện xin cấp quyền truy cập thư mục từ Admin hoặc chuyên viên B.
6. Xóa từ khóa tìm kiếm, xác nhận danh sách tự động thu hẹp lại chỉ hiển thị các hồ sơ của riêng chuyên viên A.
