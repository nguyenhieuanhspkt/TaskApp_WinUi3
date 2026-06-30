# Kế hoạch Triển khai: Hiện đại hóa UI/UX toàn diện và Sửa lỗi TaskItem - TaskApp WinUI 3

Tài liệu này mô tả chi tiết phương án thiết kế và tích hợp giao diện đáp ứng Fluent Design hệ điều hành Windows 11 cho trang màn hình chính `TaskListPage` của ứng dụng TaskApp.

---

## 1. Các hạng mục cải tiến thiết kế & UX

### A. Tích hợp NavigationView làm thanh bên (Sidebar)
* **Mục tiêu:** Thay thế thanh bên Sidebar tự vẽ bằng Control chuẩn `NavigationView` của Windows App SDK.
* **Chi tiết:** 
  - Đặt `PaneDisplayMode="LeftCompact"`, hỗ trợ thu gọn mượt mà.
  - Sử dụng các huy hiệu `InfoBadge` để hiển thị số lượng hồ sơ thời gian thực thay thế cho các Border hiển thị số lượng tự vẽ trước đó.
  - Lắng nghe sự kiện `SelectionChanged` để lọc danh sách hồ sơ nhanh chóng, đồng bộ.

### B. Thiết kế giao diện thích ứng (Responsive Layout)
* **Mục tiêu:** Ngăn chặn vỡ khung giao diện, đè chữ khi người dùng thu nhỏ cửa sổ.
* **Chi tiết:** 
  - Lắng nghe sự kiện `SizeChanged` trên Content Grid. Khi chiều rộng nhỏ hơn `900px`, hệ thống sẽ kích hoạt trạng thái `NarrowState` thông qua `VisualStateManager`.
  - Ở `NarrowState`, bảng thêm nhanh nằm ngang (`QuickInsertGrid`) sẽ bị ẩn đi, thay thế bằng StackPanel xếp chồng dọc (`QuickInsertStack`) để các TextBox hiển thị đầy đủ, không bị cắt chữ.

### C. Quản lý trạng thái Hover/Pressed bằng XAML
* **Mục tiêu:** Loại bỏ các Event-handler Pointer trong code C# giúp UI mượt mà, tối ưu hiệu năng.
* **Chi tiết:** Khai báo lại `ListView.ItemContainerStyle`, ghi đè ControlTemplate của `ListViewItem` để điều khiển hiệu ứng đổi màu nền của `RootBorder` when di chuột (`PointerOver`) và click (`Pressed`) bằng hệ thống Visual States.

### D. Tương thích Dark/Light Mode qua Theme Resources
* **Mục tiêu:** Đảm bảo chữ và nền tự động hiển thị sắc nét trên cả chế độ Sáng và Tối.
* **Chi tiết:** Loại bỏ toàn bộ màu Hex cứng (`#FAFAFA`, `#FFFFFF`, `#666666`...). Thay bằng các cọ vẽ hệ thống:
  - `CardBackgroundFillColorDefaultBrush`, `CardStrokeColorDefaultBrush`
  - `LayerFillColorDefaultBrush`
  - `TextFillColorSecondaryBrush`, `TextFillColorTertiaryBrush`

### E. Bổ sung loại hồ sơ "Thẩm tra"
* **Mục tiêu:** Giải quyết việc người dùng không thể chọn loại hồ sơ "Thẩm tra" khi thêm mới.
* **Chi tiết:** Bổ sung ComboBoxItem "Thẩm tra" vào cả 3 vị trí chọn loại task trong XAML, đồng thời ánh xạ tương ứng `"Thẩm tra" => "tham_tra"` trong code-behind.

### F. Phân quyền và Tooltip chi tiết cho TaskItem
* **Mục tiêu:** Ẩn các nút tác vụ nhanh khi không có quyền sửa đổi và hiển thị vị trí lưu trữ thực tế.
* **Chi tiết:** 
  - Thêm thuộc tính `CanUserModify` (JsonIgnore) vào `TaskItem` để ViewModel truyền kết quả kiểm tra quyền `CanModify(task)` xuống từng dòng khi nạp trang.
  - Sử dụng `CanUserModify` để ẩn/hiện các nút "Gửi ý kiến", "Hoàn thành", "Nhận lại" tương ứng trên từng dòng.
  - Gắn ToolTip hiển thị đường dẫn thư mục local đầy đủ (`CalculatedLocalPath`) lên Folder và Nhãn Mật.
  - Nhãn Mật hiển thị rõ người sở hữu: `🔒 Mật ({TargetUser})`.

### G. Sửa lỗi dòng phân trang (Pagination Row Bug)
* **Mục tiêu:** Đẩy thanh phân trang xuống cuối màn hình, không đè lên danh sách hồ sơ.
* **Chi tiết:** Thay đổi `Grid.Row="2"` thành `Grid.Row="3"` trên thẻ Border của phân trang.

---

## 2. Chi tiết các tệp thay đổi trong mã nguồn (Đã thực hiện)

### 1. Model & ViewModel
* **[TaskItem.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Models/TaskItem.cs):** Khai báo thuộc tính `CanUserModify` và thuộc tính nhãn mật động `PrivateBadgeLabel`, cập nhật logic Visibility của các nút tác vụ nhanh.
* **[TaskListViewModel.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/ViewModels/TaskListViewModel.cs):** Cập nhật thuộc tính `CanUserModify` cho từng task trong hàm phân trang `ApplyPagination()`.

### 2. Giao diện (XAML & Code-behind)
* **[NewTaskForm.xaml](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Views/NewTaskForm.xaml):** Thêm ComboBoxItem "Thẩm tra".
* **[TaskListPage.xaml](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Views/TaskListPage.xaml):** Thay thế thanh bên bằng `NavigationView`, bổ sung trạng thái `VisualStateManager` responsive, cập nhật `ItemContainerStyle` cho ListView, bổ sung Tooltip và nhãn hồ sơ mật động, sửa dòng Grid phân trang về dòng số 3.
* **[TaskListPage.xaml.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Views/TaskListPage.xaml.cs):** Cập nhật `MapCategoryFromUI`, tích hợp hàm chuyển trạng thái màn hình `OnContentSizeChanged` và hàm điều hướng `OnNavSelectionChanged`.

---

## 3. Quy trình Kiểm thử & Nghiệm thu (Verification)

### A. Kiểm thử Responsive & NavigationView
1. Co nhỏ cửa sổ chiều ngang ứng dụng dưới 900px, kiểm tra xem bảng thêm hồ sơ nhanh có tự động chuyển đổi sang dạng xếp chồng dọc không.
2. Kiểm tra xem Hamburger menu và sidebar của NavigationView có thu gọn chính xác không.

### B. Kiểm thử Phân quyền nút bấm tác vụ nhanh
1. Đăng nhập bằng tài khoản `Kietnht`.
2. Kiểm tra danh sách hồ sơ: Các nút "Gửi ý kiến" và "Hoàn thành" chỉ được hiển thị trên các hồ sơ do Kiệt quản lý (tác giả `tuank`). Trên các hồ sơ của đồng nghiệp khác, các nút này phải hoàn toàn ẩn đi.

### C. Kiểm thử Dark Mode
1. Chuyển Windows sang Dark Mode.
2. Đảm bảo toàn bộ chữ hiển thị rõ ràng, nền ListView đổi sang màu tối dịu mắt, không bị loang lổ các khoảng trắng hex cũ.
