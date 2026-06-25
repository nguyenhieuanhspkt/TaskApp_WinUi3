# Kế hoạch Triển khai: Tự động quản lý Thư mục & Phân quyền trên OneDrive

Tài liệu này tích hợp ba tính năng quan trọng:
1. **Tự động tính số Thẩm định liên tục:** Khi bấm thêm mới, tự động lấy ID lớn nhất của năm hiện tại cộng thêm 1 để đề xuất tên thư mục dạng `Thẩm định {nextId}_{username}`.
2. **Tạo mới hồ sơ:** Tự động tạo thư mục trên OneDrive và phân quyền bảo mật (chỉ Bác & chuyên viên tạo hồ sơ có quyền).
3. **Xóa hồ sơ:** Tự động đổi tên thư mục trên OneDrive bằng cách thêm hậu tố `_đã xóa` thông qua Microsoft Graph API (không xóa thư mục).

---

## 1. Quy trình Xử lý & Phân quyền Thư mục

### A. Quy trình tạo mới & Khóa quyền
Khi chuyên viên **An** bấm nút tạo mới một hồ sơ thẩm định trên App:
1. **Tính toán số Thẩm định:** App tìm mã `Id` lớn nhất của năm hiện tại trong danh sách, cộng thêm 1 để làm `nextId`. Giao diện tự động điền sẵn ô Mã nhóm/Thư mục là `Thẩm định {nextId}_an`.
2. **Khởi tạo thư mục Cloud:** App tạo thư mục mới trên OneDrive thông qua Graph API.
3. **Phá vỡ tính thừa kế (Break Inheritance):** App gửi lệnh `Invite` chính tài khoản của An vào folder với quyền `write` (đọc/ghi). Lệnh này tự động phá vỡ tính thừa kế quyền từ thư mục cha của OneDrive.
4. **Xóa bỏ quyền không liên quan:** App lấy danh sách quyền của folder vừa tạo (`GET /permissions`), duyệt qua danh sách và gửi lệnh xóa quyền (`DELETE /permissions/{id}`) đối với tất cả những người dùng khác ngoài **Bác (Admin)** và **An (Creator)**.
5. **Đồng bộ cục bộ:** OneDrive trên máy của An và Bác tự động đồng bộ thư mục mới về. Máy của Minh, Hiếu,... hoàn toàn không nhìn thấy và không đồng bộ thư mục này.

### B. Quy trình Xóa hồ sơ & Đổi tên thư mục Cloud
Khi chuyên viên hoặc Admin thực hiện xóa hồ sơ trên App:
1. App gọi API xóa dòng dữ liệu trên **Microsoft Lists**.
2. App không xóa thư mục công việc của hồ sơ đó trên OneDrive.
3. Thay vào đó, App sử dụng Graph API để tìm và đổi tên thư mục bằng cách PATCH thêm hậu tố `_đã xóa` (ví dụ: từ `Thẩm định 55_an` thành `Thẩm định 55_an_đã xóa`) để lưu trữ.

---

## 2. Các thay đổi dự kiến trong mã nguồn

### [WinUI 3 Services]

#### [MODIFY] [GraphApiService.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Services/GraphApiService.cs)
* Thêm các hàm tương tác với tài nguyên OneDrive Folder và Permission:
  * `GetYearFolderIdAsync(accessToken, driveId, rootFolderId, year)`: Tìm ID của thư mục `Năm {year}`.
  * `CreateCloudFolderAsync(accessToken, driveId, parentFolderId, folderName)`: Tạo thư mục mới trên Cloud.
  * `InviteUserToFolderAsync(accessToken, driveId, folderItemId, email, role)`: Gán quyền truy cập cho user cụ thể (dùng để phá vỡ tính thừa kế quyền).
  * `GetFolderPermissionsAsync(accessToken, driveId, folderItemId)`: Lấy danh sách phân quyền của thư mục.
  * `DeleteFolderPermissionAsync(accessToken, driveId, folderItemId, permissionId)`: Xóa quyền của một đối tượng.
  * `RenameCloudFolderAsync(accessToken, driveId, folderItemId, newName)`: Gửi yêu cầu `PATCH` để đổi tên thư mục trên OneDrive.
  * `FindFolderIdByNameAsync(accessToken, driveId, parentFolderId, folderName)`: Tìm ID của thư mục con theo tên dưới thư mục cha.

#### [MODIFY] [ApiService.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Services/ApiService.cs)
* Thêm phương thức `CreateAndSecureFolderAsync(string folderName, int year)`:
  * Phân giải ID thư mục `Năm {year}`.
  * Tạo thư mục công việc mới.
  * Gọi lệnh `Invite` chính User hiện tại và Admin (email trưởng phòng từ Settings).
  * Xóa bỏ các quyền của những người không liên quan.
* Thêm phương thức `RenameFolderOnDeleteAsync(string folderName, int year)`:
  * Phân giải ID thư mục `Năm {year}`.
  * Tìm ID của thư mục con có tên `folderName` dưới thư mục `Năm {year}`.
  * Nếu tìm thấy, thực hiện đổi tên thư mục thành `folderName + "_đã xóa"`.

#### [MODIFY] [TaskListViewModel.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/ViewModels/TaskListViewModel.cs)
* Cập nhật `DeleteTaskAsync`:
  * Gọi `_apiService.DeleteTaskAsync(task)` để xóa dữ liệu trên List.
  * Gọi `_apiService.RenameFolderOnDeleteAsync(task.Folder, task.Year)` để đổi tên thư mục trên OneDrive.

#### [MODIFY] [TaskListPage.xaml.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Views/TaskListPage.xaml.cs)
* Cập nhật `OnCreateNewTaskClick`:
  * Trước khi mở Dialog thêm mới: Tính toán `nextId` lớn nhất của năm hiện tại trong `ViewModel.AllTasks`. Điền sẵn `GroupCodeInput.Text` theo định dạng `Thẩm định {nextId}_{username}`.
  * Trước khi lưu task metadata lên Cloud, gọi `CreateAndSecureFolderAsync(folderName, year)`.
  * Nếu thành công -> Lưu hồ sơ mới.
  * Nếu thất bại -> Thông báo lỗi và dừng lại.

---

## 3. Kế hoạch Kiểm thử (Verification Plan)

### Kiểm thử Phân quyền tự động khi tạo mới:
1. Đăng nhập bằng tài khoản của **An** (`an@evn.com.vn`).
2. Bấm tạo mới hồ sơ. Xác nhận ô Mã nhóm được điền sẵn số tiếp theo liên tục (ví dụ: `Thẩm định 55_an`).
3. Lưu hồ sơ, xác nhận thư mục được tạo thành công và chỉ có **Bác** và **An** có quyền truy cập trên OneDrive Web.

### Kiểm thử Đổi tên thư mục khi Xóa hồ sơ:
1. Click chuột phải vào hồ sơ vừa tạo -> Chọn **Xóa**.
2. Xác nhận hồ sơ biến mất khỏi ứng dụng.
3. Kiểm tra trên OneDrive, xác nhận thư mục đã được đổi tên thành `Thẩm định 55_an_đã xóa` thành công.
