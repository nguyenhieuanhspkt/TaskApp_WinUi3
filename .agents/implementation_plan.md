# Kế hoạch Triển khai: Các hạng mục UI/UX còn lại cần thực hiện - TaskApp WinUI 3

Tài liệu này chỉ tập trung vào các hạng mục cải tiến giao diện (UI) và trải nghiệm người dùng (UX) còn lại chưa thực hiện trong dự án.

---

## Các hạng mục cần thực hiện (Bác sẽ trực tiếp code)

### Hạng mục 1: Đồng bộ trang thống kê (`DashboardPage.xaml`)
* **Hiện trạng:** Các ô thống kê (Đang xử lý, Đã gửi, Hoàn thành) đang dùng màu nền Hex sáng chói (`#E0F2FE`, `#FEF3C7`, `#D1FAE5`) và màu chữ Hex tối cứng. Trong Dark Mode, các ô này sẽ hiển thị như 3 khối màu sáng lớn lệch tông trên nền đen.
* **Chi tiết cần sửa:**
  - Chuyển màu nền và màu chữ của các khối thống kê thành màu bán trong suốt (Semi-transparent) để tự động thích ứng với cả 2 chế độ (Sáng/Tối):
    - **Khối Đang xử lý:**
      - Đổi màu nền của Border `Background="#E0F2FE"` thành `Background="{ThemeResource SystemAccentColor}"` kết hợp thêm thuộc tính `Opacity="0.15"` cho Border, hoặc sử dụng `{ThemeResource SystemControlHighlightAccent2Brush}`.
      - Đổi màu chữ `Foreground="#0369A1"` thành `{ThemeResource SystemAccentColor}` hoặc `{ThemeResource TextFillColorPrimaryBrush}`.
    - **Khối Đã gửi:**
      - Đổi màu nền của Border `Background="#FEF3C7"` thành màu Warning của hệ thống hoặc màu Accent kết hợp Opacity thấp (`Opacity="0.15"`).
      - Đổi màu chữ `Foreground="#B45309"` thành `{ThemeResource TextFillColorPrimaryBrush}` hoặc màu cam/vàng tối ưu cho chế độ tối.
    - **Khối Hoàn thành:**
      - Đổi màu nền của Border `Background="#D1FAE5"` thành màu Success hệ thống hoặc màu Accent kết hợp Opacity thấp (`Opacity="0.15"`).
      - Đổi màu chữ `Foreground="#047857"` thành `{ThemeResource TextFillColorPrimaryBrush}` hoặc màu xanh lá tối ưu cho chế độ tối.
    - **Khối Tổng quan:**
      - Đổi nền Border `Background="#F8FAFC"` thành `{ThemeResource CardBackgroundFillColorDefaultBrush}`.

### Hạng mục 2: Tương thích màu sắc trong Hộp thoại yêu cầu quyền (`RequestAccessDialog.xaml`)
* **Hiện trạng:** Các TextBlock `TypeText` và `OwnerText` đang dùng màu chữ xám cứng `Foreground="#666"`, gây khó đọc và thiếu tương phản khi hiển thị ở chế độ Tối.
* **Chi tiết cần sửa:**
  - Đổi thuộc tính `Foreground="#666"` thành `Foreground="{ThemeResource TextFillColorSecondaryBrush}"` ở dòng 13 và 14.

### Hạng mục 3: Chuẩn hóa nhãn lỗi trong Form tạo mới task (`NewTaskForm.xaml`)
* **Hiện trạng:** Nhãn lỗi `ErrorText` ở cuối form đang sử dụng mã màu đỏ cứng `Foreground="#E81123"`.
* **Chi tiết cần sửa:**
  - Đổi màu chữ thông báo lỗi thành tài nguyên chuẩn hệ thống:
    ```xaml
    Foreground="{ThemeResource SystemControlErrorTextForegroundBrush}"
    ```

---

## Kế hoạch Xác minh (Verification Plan)

### Kiểm thử trực quan sau khi sửa
1. Bật chế độ Tối (Dark Mode) trên Windows Settings.
2. Khởi chạy ứng dụng và kiểm tra lần lượt:
   - Giao diện Bảng thống kê Dashboard (3 ô số lượng hiển thị dịu mắt, tương phản tốt).
   - Thử mở Dialog yêu cầu quyền truy cập (khi kích hoạt từ danh sách hồ sơ).
   - Thử tạo mới task, bỏ trống tên và nhấn Lưu để kích hoạt lỗi (nhãn báo lỗi màu đỏ dịu tương thích Dark Mode).
