# Walkthrough: Khắc phục Lỗi Biên dịch và Ánh xạ Tài khoản Kietnht sang tuank

Tài liệu này tổng hợp các sửa đổi và kết quả kiểm thử sau khi sửa lỗi biên dịch trong `GraphApiService.cs` và giải quyết vấn đề đăng nhập tài khoản **Kietnht** nhưng danh mục công việc trống trơn.

---

## 1. Các lỗi đã được khắc phục

### A. Sửa lỗi Compile trong GraphApiService.cs
* **Vấn đề:** Trình biên dịch báo lỗi `CS0103: The name 'ConfigLoader' does not exist in the current context` do thiếu namespace `TaskApp_WinUI3.Helpers` trong `GraphApiService.cs`.
* **Giải pháp:** Bổ sung `using TaskApp_WinUI3.Helpers;` vào phần đầu của tệp tin.

### B. Ngăn chặn Lò rò rỉ Token (MSAL Account Leaking)
* **Vấn đề:** Cả `GetAccessTokenAsync` và `GetAccessTokenSilentAsync` ban đầu lấy tài khoản đầu tiên có sẵn trong MSAL cache (`accounts.FirstOrDefault()`), điều này khiến các chuyên viên khác khi đăng nhập lại vô tình lấy Token và quyền của Trưởng phòng (Hiếu), gây sai lệch khi đồng bộ OneDrive.
* **Giải pháp:** Cập nhật cả hai hàm lấy token tương tác và ngầm để duyệt lọc chính xác tài khoản khớp với `UserEmail` được cấu hình hoặc bắt đầu bằng `ConfigLoader.CurrentUser`.

### C. Ánh xạ Tài khoản Kietnht sang Tác giả Lịch sử tuank
* **Vấn đề:** Khi đăng nhập bằng tài khoản `Kietnht`, danh sách trống trơn do trong file CSDL JSON cục bộ không có task nào mang tên tác giả `Kietnht`. Các công việc lịch sử của chuyên viên Kiệt thực tế được lưu dưới tên tác giả cũ là **`tuank`** (gồm 78 hồ sơ).
* **Giải pháp:**
  1. **Hiển thị hồ sơ:** Trong `TaskListViewModel.IsUserOwnerOfTask`, bổ sung quy tắc ánh xạ: nếu `currentUser` là `Kietnht`, cho phép sở hữu và hiển thị các hồ sơ có tác giả là `tuank`.
  2. **Lưu trữ hồ sơ mới:** Trong `TaskListViewModel.GetDatabaseAuthorForUser`, nếu đăng nhập là `Kietnht`, hệ thống sẽ lưu tác giả của hồ sơ mới là `tuank` để đảm bảo tính tương thích và liên tục.
  3. **Tên thư mục OneDrive:** Trong `TaskListPage.xaml.cs`, khi `Kietnht` bấm thêm hồ sơ mới, hệ thống tự động điền mã thư mục đề xuất có phần hậu tố username là `tuank` (ví dụ: `Thẩm định {nextId}_tuank`), đồng bộ với phong cách đặt tên folder cũ.

---

## 2. Kết quả Biên dịch (Compilation Results)

Dự án đã được biên dịch lại và thành công hoàn toàn:
* **Kết quả:** **Build Succeeded**
* **Số lỗi:** **0 Error(s)**
* **Số cảnh báo:** **0 Warning(s)**

---

## 3. Hướng dẫn Xác minh (Verification Steps)

### Bước 1: Đăng nhập bằng Kietnht
1. Khởi chạy ứng dụng WinUI 3.
2. Tại màn hình Welcome, chọn tài khoản **Kietnht** từ ComboBox và nhấn **Bắt đầu làm việc**.
3. Hệ thống sẽ tự động cấu hình email `kietnht.vinhtan4tpp@evn.com.vn` và đường dẫn OneDrive cục bộ từ file `config.json`.
4. Xác nhận trong cửa sổ Debug Output hiển thị dòng log chính xác tài khoản lấy token ngầm là `kietnht.vinhtan4tpp@evn.com.vn` (không còn là `hieuna`).

### Bước 2: Kiểm tra Danh sách Hồ sơ
* Sau khi đăng nhập thành công, màn hình chính sẽ tải 310 hồ sơ từ file JSON cục bộ.
* Xác nhận danh sách **không còn trống trơn** mà hiển thị đầy đủ **78 công việc** cũ có tên tác giả là `tuank` thuộc quyền sở hữu của Kiệt.

### Bước 3: Thêm hồ sơ thẩm định mới
1. Nhấn nút **Hồ sơ mới**.
2. Xác nhận ô Mã nhóm/Thư mục tự động hiển thị gợi ý dạng: `Thẩm định {nextId}_tuank`.
3. Nhập dữ liệu thử nghiệm và nhấn lưu.
4. Xác nhận hồ sơ mới xuất hiện trên đầu danh sách và thư mục tương ứng được tạo, phân quyền thành công trên OneDrive.
