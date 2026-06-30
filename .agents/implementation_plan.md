# Kế hoạch Triển khai: Tinh chỉnh Nâng cao Đạt chuẩn Fluent Design - TaskApp WinUI 3

Tài liệu này đánh giá khoảng cách giữa giao diện hiện tại của TaskApp với tiêu chuẩn Fluent Design chính thức của Microsoft trên Windows 11, đồng thời đề xuất các hạng mục tinh chỉnh cụ thể để đạt tiêu chuẩn này.

---

## Tiêu chí đánh giá Fluent Design & Khoảng cách hiện tại

Để một ứng dụng WinUI 3 đạt chuẩn **Fluent Design** của Windows 11, giao diện cần thỏa mãn 4 trụ cột lõi dưới đây. Dưới đây là đánh giá chi tiết các điểm cần hoàn thiện:

### Trụ cột 1: Chất liệu (Material - Mica Backdrop)
* **Tiêu chuẩn:** Nền cửa sổ ứng dụng Windows 11 bắt buộc sử dụng chất liệu **Mica** (tự động hòa trộn màu nền của cửa sổ với hình nền desktop của người dùng).
* **Khoảng cách:** Hiện tại cửa sổ chính `MainWindow` vẫn dùng màu nền xám trơn tĩnh (`ApplicationPageBackgroundThemeBrush`), chưa bật hiệu ứng kính mờ Mica.
* **Đề xuất:** Kích hoạt `MicaController` hoặc helper `SystemBackdrop` trong code-behind của `MainWindow.xaml.cs`.

### Trụ cột 2: Chuyển động (Motion - Transitions)
* **Tiêu chuẩn:** Mọi sự thay đổi (tải danh sách, lọc, xóa, chuyển trang) phải có chuyển động trượt/mượt.
* **Khoảng cách:** Khi người dùng đổi bộ lọc (ví dụ: từ "Tất cả" sang "Đang xử lý") hoặc phân trang, các dòng task biến mất/xuất hiện đột ngột không có animation.
* **Đề xuất:** Bổ sung `ItemContainerTransitions` với `AddDeleteThemeTransition` và `ReorderThemeTransition` vào ListView chính của `TaskListPage.xaml`.

### Trụ cột 3: Độ sâu & Đổ bóng (Depth - ThemeShadow)
* **Tiêu chuẩn:** Phân cấp thông tin rõ ràng bằng bóng đổ vật lý (ThemeShadow) kết hợp độ cao trục Z (Translation) khi di chuột qua.
* **Khoảng cách:** Các thẻ Card task đang hiển thị phẳng hoàn toàn, chưa có hiệu ứng nổi bật khi Hover.
* **Đề xuất:** Kết hợp thuộc tính `Translation` (ví dụ: nâng trục Z lên `8` khi PointerOver) kết hợp với `ThemeShadow` trong visual state của ListViewItem để tạo độ sâu 3D chân thực.

### Trụ cột 4: Hệ thống phông chữ (Typography - Segoe UI Variable)
* **Tiêu chuẩn:** Sử dụng phông chữ Fluent chuẩn hệ thống và các TextStyle định nghĩa sẵn (`TitleTextBlockStyle`, `BodyTextBlockStyle`) thay vì đặt cỡ chữ tĩnh hardcode.
* **Khoảng cách:** Nhiều TextBlock đang dùng `FontSize` tĩnh cố định (15, 13, 11, 10), dễ bị lệch tỉ lệ khi người dùng phóng to/thu nhỏ hệ thống (DPI Scaling).
* **Đề xuất:** Chuyển đổi các TextBlock sang sử dụng `Style="{StaticResource BodyTextBlockStyle}"`, `Style="{StaticResource CaptionTextBlockStyle}"` chuẩn WinUI.

---

## Các hạng mục cần thực hiện (Bác sẽ trực tiếp code)

### Hạng mục 1: Kích hoạt Mica Backdrop cho cửa sổ chính (`MainWindow.xaml.cs`)
* **Cách thực hiện:** Trong code-behind `MainWindow.xaml.cs`, thiết lập hệ thống Mica Backdrop sử dụng `Window.SystemBackdrop` hoặc `MicaBackdrop` có sẵn của WinUI 3:
  ```csharp
  public MainWindow()
  {
      this.InitializeComponent();
      // Kích hoạt chất liệu Mica cho Window
      this.SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop();
      ...
  }
  ```

### Hạng mục 2: Tích hợp hiệu ứng chuyển động trượt mượt mà cho Danh sách (`TaskListPage.xaml`)
* **Cách thực hiện:** Bổ sung `ItemContainerTransitions` vào bên trong control `ListView` trong file `TaskListPage.xaml`:
  ```xaml
  <ListView Grid.Row="2" ...>
      <ListView.ItemContainerTransitions>
          <TransitionCollection>
              <AddDeleteThemeTransition/>
              <ReorderThemeTransition/>
          </TransitionCollection>
      </ListView.ItemContainerTransitions>
      ...
  </ListView>
  ```

### Hạng mục 3: Đổ bóng nổi 3D động cho Thẻ Card Task (`TaskListPage.xaml`)
* **Cách thực hiện:**
  - Định nghĩa một `<ThemeShadow x:Name="CardShadow" />` trong phần Resources.
  - Thiết lập thuộc tính `Shadow="{StaticResource CardShadow}"` và `Translation="0,0,0"` trên `RootBorder` trong template ListViewItem.
  - Sử dụng VisualStateManager để nâng độ cao trục Z (`Translation="0,0,8"`) khi ở trạng thái `PointerOver`, tạo bóng đổ động chân thực khi di chuột qua.

### Hạng mục 4: Sửa lỗi mờ nhạt nút tác vụ nhanh (Button Opacity Bug - `TaskListPage.xaml`)
* **Cách thực hiện:** Các nút tác vụ nhanh ("Gửi ý kiến", "Hoàn thành", "Hoàn thành (rà soát cuối)") đang bị gán `Opacity="0.15"` trực tiếp trên thẻ `<Button>`, khiến toàn bộ icon và text bên trong bị mờ đi trông như bị khóa (Disabled). Bác cần loại bỏ thuộc tính `Opacity="0.15"` trên thẻ `<Button>` và khai báo nền bằng SolidColorBrush có Opacity riêng:
  ```xaml
  <Button Width="34" Height="34" CornerRadius="8" BorderThickness="0" ...>
      <Button.Background>
          <SolidColorBrush Color="{ThemeResource SystemAccentColor}" Opacity="0.15"/>
      </Button.Background>
      <FontIcon Glyph="&#xE736;" FontSize="12" Foreground="{ThemeResource SystemAccentColor}"/>
  </Button>
  ```

---


## Kế hoạch Xác minh (Verification Plan)

### Kiểm thử Hiệu ứng Kính Mica
1. Di chuyển cửa sổ ứng dụng qua các vùng màu nền Desktop khác nhau.
2. Kiểm tra xem phần nền ứng dụng có phản chiếu màu nhẹ tương ứng của hình nền desktop không.

### Kiểm thử Hiệu ứng chuyển động (Motion)
1. Thử click chuyển đổi các bộ lọc ở Sidebar (ví dụ: click "Đang xử lý", "Đã gửi").
2. Đảm bảo các task cũ trượt đi và các task mới xuất hiện thông qua hiệu ứng trượt trơn tru (không giật cục).
