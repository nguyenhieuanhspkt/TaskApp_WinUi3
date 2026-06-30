# Kế hoạch Triển khai: Các hạng mục UI/UX còn lại cần thực hiện - TaskApp WinUI 3

Tài liệu này chỉ tập trung vào các hạng mục cải tiến giao diện (UI) và trải nghiệm người dùng (UX) còn lại chưa thực hiện trong dự án.

---

## Các hạng mục cần thực hiện (Bác sẽ trực tiếp code)

### Hạng mục 1: Đồng bộ trang thống kê (`DashboardPage.xaml`)
* **Hiện trạng:** Các ô thống kê (Đang xử lý, Đã gửi, Hoàn thành) đang dùng màu nền Hex sáng chói (`#E0F2FE`, `#FEF3C7`, `#D1FAE5`) và màu chữ Hex tối cứng. Trong Dark Mode, các ô này sẽ hiển thị như 3 khối màu sáng lớn lệch tông trên nền đen.
* **Chi tiết cần sửa:**
  - Chuyển màu nền và màu chữ của các khối thống kê thành màu bán trong suốt (Semi-transparent) để tự động thích ứng với cả 2 chế độ (Sáng/Tối):
    - **Khối Đang xử lý:**
      - Đổi `Background="#E0F2FE"` thành `Background="{ThemeResource SystemAccentColor}"` kết hợp thêm thuộc tính `Opacity="0.15"` cho Border, hoặc dùng `{ThemeResource SystemControlHighlightAccent2Brush}`.
      - Đổi `Foreground="#0369A1"` của chữ và số thành `{ThemeResource SystemAccentColor}` hoặc `{ThemeResource TextFillColorPrimaryBrush}`.
    - **Khối Đã gửi:**
      - Đổi `Background="#FEF3C7"` thành màu Warning của hệ thống hoặc màu Accent kết hợp Opacity thấp.
      - Đổi màu chữ `Foreground="#B45309"` thành `{ThemeResource TextFillColorPrimaryBrush}` hoặc màu cam/vàng tối ưu cho chế độ tối.
    - **Khối Hoàn thành:**
      - Đổi `Background="#D1FAE5"` thành màu Success hệ thống hoặc màu Accent kết hợp Opacity thấp.
      - Đổi màu chữ `Foreground="#047857"` thành `{ThemeResource TextFillColorPrimaryBrush}` hoặc màu xanh lá tối ưu cho chế độ tối.

### Hạng mục 2: Cập nhật màu sắc cho các Hộp thoại phụ còn lại (Dialogs)
* **Hiện trạng:** Các dialog (`ApproveRequestsDialog.xaml`, `TaskHistoryDialog.xaml`, `TransferLinkDialog.xaml`) vẫn chứa nhiều nền và viền màu hex tĩnh sáng, gây lệch tông khi hiển thị ở chế độ Tối.
* **Chi tiết cần sửa:**
  - Trong `ApproveRequestsDialog.xaml`:
    - Viền item: Thay `BorderBrush="#E5E7EB"` bằng `BorderBrush="{ThemeResource CardStrokeColorDefaultBrush}"`.
    - Màu chữ phụ: Thay màu cứng bằng `{ThemeResource TextFillColorTertiaryBrush}`.
  - Trong `TaskHistoryDialog.xaml`:
    - Khối thông tin: Thay `Background="#F0F4F8"` thành `Background="{ThemeResource LayerFillColorDefaultBrush}"` hoặc `{ThemeResource CardBackgroundFillColorSecondaryBrush}`.
  - Trong `TransferLinkDialog.xaml`:
    - Khối Hướng dẫn: Thay `Background="#FFF3E0"` thành `Background="{ThemeResource LayerFillColorDefaultBrush}"` hoặc sử dụng màu Accent hệ thống kết hợp độ đục thấp.

---

## Kế hoạch Xác minh (Verification Plan)

### Kiểm thử trực quan sau khi sửa
1. Bật chế độ Tối (Dark Mode) trên Windows Settings.
2. Khởi chạy ứng dụng và kiểm tra lần lượt:
   - Giao diện Bảng thống kê (3 ô số lượng hiển thị dịu mắt, tương phản tốt).
   - Mở thử các Dialog: Duyệt yêu cầu, Lịch sử tác vụ, Chuyển file LAN (Tất cả phải chuyển sang nền sẫm đồng bộ).
