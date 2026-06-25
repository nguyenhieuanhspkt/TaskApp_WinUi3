# Kế hoạch Triển khai: Sửa lỗi Compile và Ánh xạ Tài khoản Kietnht sang tuank

Tài liệu này mô tả chi tiết phương án khắc phục lỗi biên dịch của `GraphApiService.cs` và giải quyết vấn đề danh mục công việc trống trơn khi đăng nhập bằng tài khoản `Kietnht`.

## Vấn đề hiện tại
1. **Lỗi biên dịch:** `GraphApiService.cs` sử dụng `ConfigLoader` mà không khai báo namespace `TaskApp_WinUI3.Helpers` dẫn đến lỗi `CS0103: The name 'ConfigLoader' does not exist in the current context`.
2. **Lộ token / Cache nhầm:** Hàm `GetAccessTokenSilentAsync` đang lấy tài khoản đầu tiên trong MSAL cache (`accounts.FirstOrDefault()`) thay vì lọc theo email của user hiện hành. Điều này dẫn đến việc user này đăng nhập nhưng MSAL lại lấy token của user khác (ví dụ: `hieuna`).
3. **Trống trơn công việc của Kietnht:** 
   - Trong tệp cơ sở dữ liệu `tasks.json` trên OneDrive cục bộ, không có hồ sơ nào mang tên tác giả là `Kietnht` hay `kietnht`. 
   - Thực tế, các công việc trước đây của chuyên viên Kiệt được ghi dưới tên tác giả cũ là `tuank` (gồm 78 hồ sơ ở năm 2026 và 10 hồ sơ ở năm 2025).
   - Vì vậy, hệ thống cần thiết lập ánh xạ hai chiều giữa tài khoản đăng nhập hiện tại `Kietnht` và tên tác giả dữ liệu cũ `tuank` (giống như đã làm cho `Chinvn` -> `admins`).

---

## Các thay đổi đề xuất

### 1. Dịch vụ Hệ thống (Services)

#### [MODIFY] [GraphApiService.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Services/GraphApiService.cs)
* Thêm import `using TaskApp_WinUI3.Helpers;` để sửa lỗi compile.
* Cập nhật `GetAccessTokenSilentAsync`:
  * Thay thế việc lấy `accounts.FirstOrDefault()` bằng logic lọc khớp email `UserEmail` hoặc bắt đầu bằng `ConfigLoader.CurrentUser`, đảm bảo token trả về thuộc về chính xác tài khoản đang đăng nhập.

### 2. ViewModels

#### [MODIFY] [TaskListViewModel.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/ViewModels/TaskListViewModel.cs)
* Cập nhật `IsUserOwnerOfTask`:
  * Ánh xạ thêm điều kiện: Nếu `currentUser` là `Kietnht` (không phân biệt hoa thường), cho phép sở hữu các hồ sơ có `taskAuthor` là `tuank`.
* Cập nhật `GetDatabaseAuthorForUser`:
  * Nếu `username` là `Kietnht`, trả về `"tuank"` để ghi nhận các hồ sơ mới dưới định dạng tác giả cũ đồng bộ.

### 3. Giao diện (Views)

#### [MODIFY] [TaskListPage.xaml.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Views/TaskListPage.xaml.cs)
* Cập nhật phần đề xuất mã thư mục/nhóm hồ sơ mới (`OnCreateNewTaskClick`):
  * Ánh xạ nếu `ConfigLoader.CurrentUser` là `Kietnht`, chuyển đổi folder prefix thành `tuank` (dạng `Thẩm định {nextId}_tuank`) để đồng bộ với định dạng đặt tên cũ trên OneDrive.

---

## Kế hoạch Xác minh (Verification Plan)

### Kiểm tra Biên dịch
* Chạy lệnh `dotnet build` để đảm bảo dự án biên dịch thành công 100% không còn lỗi cú pháp nào.

### Kiểm tra Hiển thị danh mục công việc của Kietnht
1. Chạy ứng dụng, chọn tài khoản `Kietnht` ở màn hình đăng nhập.
2. Xác nhận thông tin log:
   - `Đăng nhập thành công với user: Kietnht`
   - `[GraphApiService] Đang thử lấy Token ngầm cho tài khoản: kietnht.vinhtan4tpp@evn.com.vn...` (Không còn lấy nhầm tài khoản của Hiếu).
3. Xác nhận trên màn hình danh sách hồ sơ: Hiển thị đầy đủ các công việc cũ của `tuank` (hơn 70 hồ sơ).

### Kiểm tra Tạo mới hồ sơ cho Kietnht
1. Bấm nút **"Hồ sơ mới"** trên dashboard khi đăng nhập là `Kietnht`.
2. Xác nhận ô Mã nhóm/Thư mục được điền tự động là `Thẩm định {nextId}_tuank`.
3. Điền thông tin và lưu lại. Xác nhận hồ sơ mới xuất hiện trên danh sách và thư mục OneDrive tương ứng được khởi tạo thành công.
