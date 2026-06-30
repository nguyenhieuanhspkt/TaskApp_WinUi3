# Kế hoạch thực hiện: Cải tiến toàn diện trải nghiệm UI/UX (Kéo giãn tối đa mật độ thông tin)

Kế hoạch này đề xuất các giải pháp nâng cấp giao diện UI/UX theo hướng thực chiến, loại bỏ khoảng trống thừa để tận dụng tối đa không gian màn hình lớn phục vụ nghiệp vụ thẩm định hồ sơ của EVN.

---

## 1. Rủi ro còn tồn tại trong giao diện hiện tại (Remaining UI/UX Risks)

- **Rủi ro trải nghiệm thực tế kém (Enterprise UX Flaws)**: 
  - *Lãng phí không gian hiển thị (Screen Real Estate Waste)*: Việc giới hạn chiều rộng 1200px chừa hai khoảng trống lớn ở hai bên là một sự lãng phí tài nguyên màn hình vô ích trên các máy tính trạm làm việc của EVN.
  - *Cắt cụt tên dự án dài (Truncated Title & Text Wrap)*: Các dự án thẩm định của EVN thường có tên rất dài (chứa nhiều mã số hợp đồng, ngày tháng, tên thiết bị). Việc thu hẹp chiều rộng khiến tiêu đề bị xuống dòng nhiều lần hoặc bị cắt mất chữ, gây cản trở lớn cho việc đọc lướt và nhận diện hồ sơ của chuyên viên.
  - *Mật độ thông tin thấp (Low Information Density)*: Các thông tin phụ bị dồn ép chật chội trong khi không gian bên ngoài bị bỏ trống, làm giảm năng suất xử lý công việc.

---

## 2. Vấn đề cần giải quyết (Problem Statement)

Loại bỏ giới hạn chiều rộng MaxWidth, kéo giãn giao diện ra toàn bộ chiều rộng màn hình (`HorizontalAlignment="Stretch"`) để tối ưu hóa không gian hiển thị, giúp hiển thị trọn vẹn tên dự án dài của EVN trên một dòng và tăng tối đa mật độ thông tin hữu ích.

---

## 3. Chi tiết các bước thực hiện (Proposed Action Plan)

### Bước 1: Kéo giãn giao diện toàn màn hình (Full Width & Stretch Layout)

* **Tên bước công việc cần làm**: Loại bỏ giới hạn MaxWidth trên danh sách hồ sơ và thanh Quick Add.
* **Nội dung phương pháp thực hiện**:
  Tại file [TaskListPage.xaml](file:///d:/WinUI3/Views/TaskListPage.xaml):
  1. Trong thẻ `<ListView>` của danh sách nhiệm vụ (dòng 281), **xóa bỏ hoàn toàn** thuộc tính `MaxWidth="1200"` và chuyển `HorizontalAlignment` thành `Stretch`.
  2. Tại thẻ `<Border>` của Quick Insert Panel (dòng 218) và các Grid con bên trong, đảm bảo đặt `HorizontalAlignment="Stretch"` để kéo giãn đồng bộ với ListView.
* **Mục tiêu đạt được**: Tận dụng 100% chiều rộng màn hình, giải phóng hai khoảng trống thừa ở hai bên.

---

### Bước 2: Tái cấu trúc Card hiển thị tên dự án dài

* **Tên bước công việc cần làm**: Tối ưu hóa layout bên trong Card để tận dụng chiều rộng kéo giãn.
* **Nội dung phương pháp thực hiện**:
  1. Cấu hình tiêu đề dự án `TextBlock` hiển thị tên task cho phép kéo giãn tự nhiên, không bị bó hẹp không gian, giúp hiển thị trọn vẹn các tên dự án dài của EVN trên 1 dòng duy nhất.
  2. Đưa badge quá hạn/đang xử lý sát ngay sau tiêu đề dự án.
  3. Tăng khoảng cách dọc (`Spacing="8"`) giữa dòng Tiêu đề, Dòng 2 và Dòng 3 để tạo sự thoáng đãng cho khối văn bản.
* **Mục tiêu đạt được**: Tiêu đề dự án hiển thị đầy đủ, không bị cắt chữ hay xuống dòng lỗi mốt, luồng thông tin trải dài tự nhiên dễ đọc.

---

### Bước 3: Nâng cao độ tương phản thông tin phụ (Metadata Contrast)

* **Tên bước công việc cần làm**: Điều chỉnh kiểu chữ (Typography) và hệ màu sắc hiển thị cho thông tin phụ.
* **Nội dung phương pháp thực hiện**:
  Tại file [TaskListPage.xaml](file:///d:/WinUI3/Views/TaskListPage.xaml), tìm các thẻ `TextBlock` và `FontIcon` hiển thị mã gói thầu, ngày nhận, hạn xử lý:
  1. Tăng kích thước phông chữ lên `FontSize="11"`.
  2. Thay đổi màu chữ sang màu xám đậm tương phản cao:
     `Foreground="{ThemeResource TextFillColorSecondaryBrush}"` hoặc `#4B5563`.
* **Mục tiêu đạt được**: Đọc nhanh thông tin chi tiết của hồ sơ mà không bị mỏi mắt.

---

## 4. Kế hoạch kiểm thử & Xác minh (Verification Plan)

### Kiểm thử thủ công (Manual Verification)
1. Khởi chạy ứng dụng và phóng to toàn màn hình.
2. Xác nhận danh sách hồ sơ và thanh Quick Add kéo giãn sát mép trái/phải màn hình, không còn khoảng trống thừa 2 bên.
3. Xác nhận các tên dự án dài của EVN hiển thị đầy đủ trên một dòng, dễ đọc lướt và không bị cắt chữ.
