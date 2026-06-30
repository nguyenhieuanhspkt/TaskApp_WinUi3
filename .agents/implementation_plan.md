# Kế hoạch Triển khai: Các hạng mục UI/UX cần thực hiện tiếp theo - TaskApp WinUI 3

Tài liệu này liệt kê các hạng mục cải tiến giao diện (UI) và trải nghiệm người dùng (UX) còn lại cần được thực hiện để ứng dụng tương thích hoàn toàn với hệ thống Windows 11 (bao gồm cả chế độ Dark Mode và chuẩn Fluent Design).

---

## Các hạng mục cần thực hiện (Bác sẽ trực tiếp code)

### Hạng mục 1: Hiện đại hóa màn hình Đăng nhập (`LoginPage.xaml`)
* **Hiện trạng:** Nền trang đăng nhập dùng dải màu gradient hex sáng cố định (`#F8FAFC` và `#E2E8F0`). Khi chuyển sang Dark Mode, nền vẫn sáng trưng, gây chói mắt và không ăn khớp với hệ thống.
* **Chi tiết cần sửa:**
  - Thay thế `LinearGradientBrush` bằng màu nền chuẩn hệ thống:
    ```xaml
    Background="{ThemeResource ApplicationPageBackgroundThemeBrush}"
    ```
  - Thay đổi màu chữ nhãn và màu thẻ card chứa form sang cọ vẽ động:
    - Card chứa Form: Thay `Background` và `BorderBrush` bằng `{ThemeResource CardBackgroundFillColorDefaultBrush}` và `{ThemeResource CardStrokeColorDefaultBrush}`.
    - Chữ tiêu đề phụ: Thay màu cứng bằng `{ThemeResource TextFillColorSecondaryBrush}`.

### Hạng mục 2: Tối ưu hóa trang cấu hình (`SettingsPage.xaml`)
* **Hiện trạng:** Đang sử dụng các màu Hex sáng cứng làm nền thẻ card (`#FFFFFF`) và viền (`#E5E5E5`). Khi bật chế độ Tối, phần nội dung trang cấu hình sẽ bị chói và viền trắng quá nổi bật.
* **Chi tiết cần sửa:**
  - Thay màu nền card `#FFFFFF` bằng `{ThemeResource CardBackgroundFillColorDefaultBrush}`.
  - Thay màu viền `#E5E5E5` bằng `{ThemeResource CardStrokeColorDefaultBrush}`.
  - Nền khối mời người dùng (`#F9FAFB`) thay bằng `{ThemeResource LayerFillColorDefaultBrush}`.

### Hạng mục 3: Đồng bộ trang thống kê (`DashboardPage.xaml`)
* **Hiện trạng:** Các ô thống kê (Đang xử lý, Đã gửi, Hoàn thành) đang dùng màu nền Hex sáng chói (`#E0F2FE`, `#FEF3C7`, `#D1FAE5`) và màu chữ Hex tối cứng. Trong Dark Mode, các ô này sẽ hiển thị như 3 khối màu sáng lớn lệch tông trên nền đen.
* **Chi tiết cần sửa:**
  - Chuyển màu nền và màu chữ của các khối thống kê thành màu bán trong suốt (Semi-transparent accent/semantic colors) để tự động thích ứng với cả 2 chế độ:
    - **Ô Đang xử lý:** Thay nền thành `{ThemeResource SystemAccentColor}` với `Opacity="0.15"` hoặc dùng `{ThemeResource SystemControlHighlightAccent2Brush}`.
    - **Ô Đã gửi:** Sử dụng màu Warning của hệ thống kết hợp Opacity thấp.
    - **Ô Hoàn thành:** Sử dụng màu Success của hệ thống kết hợp Opacity thấp.

### Hạng mục 4: Cập nhật màu sắc cho các Hộp thoại phụ (Dialogs)
* **Hiện trạng:** Các dialog (`PermissionEditorDialog.xaml`, `ApproveRequestsDialog.xaml`, `TaskHistoryDialog.xaml`, `TransferLinkDialog.xaml`) vẫn chứa nhiều nền và viền màu hex tĩnh sáng như `#F3F3F3`, `#F9FAFB`, `#EEE`, `#FFF3E0`, gây lệch tông khi hiển thị ở chế độ Tối.
* **Chi tiết cần sửa:**
  - Trong `PermissionEditorDialog.xaml`:
    - Nền Header template của ListView: Thay `#F3F3F3` thành `{ThemeResource LayerFillColorDefaultBrush}`.
    - Khối mời người dùng ở đáy: Thay `#F9FAFB` thành `{ThemeResource CardBackgroundFillColorSecondaryBrush}`.
    - Confirm Overlay: Thay nền `White` thành `{ThemeResource CardBackgroundFillColorDefaultBrush}`.
  - Trong `ApproveRequestsDialog.xaml`:
    - Viền item: Thay `#E5E7EB` thành `{ThemeResource CardStrokeColorDefaultBrush}`.
  - Trong `TaskHistoryDialog.xaml`:
    - Khối thông tin: Thay `#F0F4F8` thành `{ThemeResource LayerFillColorDefaultBrush}`.
  - Trong `TransferLinkDialog.xaml`:
    - Khối Hướng dẫn: Thay `#FFF3E0` thành `{ThemeResource LayerFillColorDefaultBrush}` hoặc màu Warning hệ thống kết hợp độ đục thấp.

---

## Kế hoạch Xác minh (Verification Plan)

### Kiểm thử trực quan sau khi sửa
1. Bật chế độ Tối (Dark Mode) trên Windows Settings.
2. Khởi chạy ứng dụng và kiểm tra lần lượt:
   - Giao diện màn hình Đăng nhập (Màu nền sẫm, card bo tròn hài hòa).
   - Giao diện Bảng thống kê (3 ô số lượng hiển thị dịu mắt, độ tương phản chữ tốt).
   - Giao diện cài đặt Settings (Nền tối đồng đều).
   - Mở thử các Dialog: Quản lý quyền, Rà soát cuối, Chuyển file LAN (Tất cả phải chuyển sang nền sẫm đồng bộ).
