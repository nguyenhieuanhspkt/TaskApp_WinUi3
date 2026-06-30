# Kế hoạch Cải tiến & Đồng bộ Giao diện UI/UX - TaskApp WinUI 3

Tài liệu này đề xuất phương án chi tiết để tối ưu hóa thiết kế giao diện (UI) và trải nghiệm người dùng (UX) trên các trang chính của ứng dụng TaskApp, đáp ứng các tiêu chuẩn thiết kế Fluent Design của Windows 11.

---

## 1. Đánh giá chi tiết về trình bày thông tin trên `TaskItem`

Qua kiểm tra tệp tin XAML và code-behind của `TaskListPage.xaml` cùng với model `TaskItem.cs`, em phát hiện một số điểm bất hợp lý và cơ hội cải tiến trải nghiệm trực quan đối với thẻ hồ sơ (`TaskItem`):

### A. Thiếu phân loại "Thẩm tra" trên giao diện (Bug)
* **Vấn đề:** Trong cơ sở dữ liệu và model `TaskItem.cs`, hệ thống hỗ trợ 3 loại task chính là `du_toan` (Dự toán), `dau_thau` (Đấu thầu), và `tham_tra` (Thẩm tra). Tuy nhiên, trên cả form nhập nhanh ở toolbar và hộp thoại thêm mới `NewTaskForm.xaml`, ComboBox chỉ có 3 mục: "Dự toán", "Đấu thầu", "Khác" (mục "Thẩm tra" hoàn toàn bị bỏ quên).
* **Đề xuất:** Bổ sung thêm mục "Thẩm tra" vào tất cả các ComboBox chọn loại task, đồng thời bổ sung logic map `"Thẩm tra" => "tham_tra"` vào hàm `MapCategoryFromUI`.

### B. Thiếu Tooltip đường dẫn cục bộ (UX Improvement)
* **Vấn đề:** TaskItem hiển thị thuộc tính `Folder` dưới dạng tên thư mục vật lý (ví dụ: `Thẩm định 1_hieuna_3`). Tuy nhiên, người dùng không biết thư mục này thực tế nằm ở đâu trên ổ cứng máy tính của họ.
* **Đề xuất:** Gắn thuộc tính `CalculatedLocalPath` làm ToolTip cho icon thư mục hoặc tên thư mục:
  ```xaml
  ToolTipService.ToolTip="{x:Bind CalculatedLocalPath, Mode=OneWay}"
  ```
  Nhờ đó, khi di chuột qua biểu tượng thư mục, người dùng sẽ thấy ngay đường dẫn đầy đủ trên ổ đĩa local (ví dụ: `D:\OneDrive - EVN\Tổ Thẩm định\Năm 2026\Thẩm định 1_hieuna_3`).

### C. Lộ nút tác vụ nhanh khi không có quyền (UX/Security Bug)
* **Vấn đề:** Các nút tác vụ nhanh ("Gửi ý kiến" và "Hoàn thành") hiển thị dựa trên trạng thái hồ sơ (`Status == "doing"` / `Status == "sent"`). Một chuyên viên bình thường có thể nhìn thấy các nút này trên các hồ sơ của đồng nghiệp khác, nhưng khi click vào sẽ bị báo lỗi chặn quyền của hệ thống.
* **Đề xuất:** 
  1. Thêm thuộc tính `[JsonIgnore] public bool CanUserModify { get; set; } = true;` vào `TaskItem.cs`.
  2. Trong ViewModel, khi tải hoặc lọc danh sách, duyệt qua các item và gán `task.CanUserModify = CanModify(task)`.
  3. Cập nhật visibility của các nút trong `TaskItem.cs` để kết hợp kiểm tra quyền sửa đổi:
     `SentButtonVisibility => (Status == "doing" && CanUserModify) ? Visible : Collapsed;`

### D. Thông tin Hồ sơ Mật (UX Improvement)
* **Vấn đề:** Thẻ hồ sơ mật chỉ ghi chung chung là `🔒 Mật` mà không chỉ rõ hồ sơ đó thuộc quyền truy cập của ai (đối với Admin/Lãnh đạo).
* **Đề xuất:** Cập nhật nhãn hiển thị thành `🔒 Mật ({Author})` hoặc bổ sung Tooltip để người có thẩm quyền dễ dàng biết hồ sơ mật này của chuyên viên nào.

---

## 2. Các thay đổi đề xuất (Bác sẽ trực tiếp code)

### [MODIFY] [TaskItem.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Models/TaskItem.cs)
* Thêm thuộc tính `CanUserModify`:
  ```csharp
  [JsonIgnore]
  public bool CanUserModify { get; set; } = true;
  ```
* Cập nhật các thuộc tính Visibility để kiểm tra `CanUserModify`:
  ```csharp
  [JsonIgnore]
  public Microsoft.UI.Xaml.Visibility SentButtonVisibility =>
      (Status == "doing" && CanUserModify) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

  [JsonIgnore]
  public Microsoft.UI.Xaml.Visibility DoneButtonVisibility =>
      (Status == "doing" && CanUserModify) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

  [JsonIgnore]
  public Microsoft.UI.Xaml.Visibility SentCompleteButtonVisibility =>
      (Status == "sent" && CanUserModify) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

  [JsonIgnore]
  public Microsoft.UI.Xaml.Visibility ReceiveBackButtonVisibility =>
      (Status == "sent" && CanUserModify) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
  ```

### [MODIFY] [TaskListViewModel.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/ViewModels/TaskListViewModel.cs)
* Trong hàm `FilterAndSearchTasks` (hoặc sau khi phân trang `ApplyPagination`), cập nhật thuộc tính `CanUserModify` cho từng task hiển thị:
  ```csharp
  foreach (var item in page)
  {
      item.CanUserModify = CanModify(item);
  }
  ```

### [MODIFY] [TaskListPage.xaml](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Views/TaskListPage.xaml)
* **Phân loại hồ sơ:** Thêm `<ComboBoxItem Content="Thẩm tra"/>` vào cả `QuickCategoryInput` và `CategoryInput`.
* **Tooltip thư mục:** Gắn `ToolTipService.ToolTip="{x:Bind CalculatedLocalPath, Mode=OneWay}"` vào TextBlock hoặc FontIcon hiển thị tên thư mục.
* **Sửa lỗi Phân trang (Pagination Row Bug):** Cập nhật thuộc tính `Grid.Row="2"` thành `Grid.Row="3"` trên thẻ `<Border>` chứa phần điều hướng phân trang (Pagination) ở cuối file để tránh đè đè lên ListView ở Row 2.


### [MODIFY] [TaskListPage.xaml.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Views/TaskListPage.xaml.cs)
* Cập nhật hàm `MapCategoryFromUI` để map `"Thẩm tra" => "tham_tra"`.

---

## 3. Kế hoạch Xác minh (Verification Plan)

### Kiểm thử Thao tác nhanh & Phân quyền
1. Đăng nhập bằng tài khoản không phải Admin (ví dụ: `Kietnht`).
2. Kiểm tra danh sách hồ sơ:
   * Trên hồ sơ do chính mình quản lý (Author = `tuank`/`Kietnht`): Các nút "Gửi ý kiến" và "Hoàn thành" **phải xuất hiện**.
   * Trên hồ sơ của người khác: Các nút này **phải biến mất hoàn toàn**.

### Kiểm thử Thêm mới loại "Thẩm tra"
1. Thử tạo mới hồ sơ thông qua thanh Toolbar nhanh và Dialog, chọn loại "Thẩm tra".
2. Xác nhận hồ sơ lưu xuống file JSON có `"category": "tham_tra"`, hiển thị nhãn màu xanh ngọc đẹp mắt trên UI.
