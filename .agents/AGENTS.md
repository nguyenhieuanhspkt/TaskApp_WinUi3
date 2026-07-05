# Quy tắc làm việc và Kiến trúc dự án TaskApp WinUI 3

Tài liệu này định nghĩa các quy tắc thiết kế, hành vi hệ thống và cấu trúc thư mục của dự án để đảm bảo tính đồng nhất cho các lần phát triển tiếp theo.

## 1. Chế độ Ngoại tuyến (Offline Mode)
* **Nguyên tắc kích hoạt**: Khi ứng dụng không thể kết nối tới Backend Python (FastAPI `/api/tasks`), hệ thống phải tự động bắt lỗi kết nối và chuyển sang chế độ ngoại tuyến (Offline Mode) thay vì báo lỗi crash UI.
* **Nguồn dữ liệu dự phòng**: Nạp dữ liệu từ các file `tasks.json` cục bộ nằm trong thư mục OneDrive của người dùng hiện tại.
* **Đường dẫn tệp tin**: Quét các thư mục con tương ứng với năm trong thư mục gốc OneDrive:
  - `[OneDrive_Local_Root]\Năm 2025\TaskApp\tasks.json`
  - `[OneDrive_Local_Root]\Năm 2026\TaskApp\tasks.json`
* **Xử lý dữ liệu JSON**: 
  - Gộp (merge) danh sách từ tất cả các file năm lại thành một danh sách duy nhất.
  - Sắp xếp (Sort) theo thứ tự Năm giảm dần, sau đó đến ID giảm dần.
  - **Cấu hình giải tuần tự hóa**: Bắt buộc sử dụng cấu hình `NumberHandling = JsonNumberHandling.AllowReadingFromString` trong `JsonSerializerOptions` để tự động xử lý các giá trị số (như ID hoặc Year) được lưu dưới dạng chuỗi kí tự (ví dụ: `"year": "2026"`), tránh lỗi crash hoặc dữ liệu trống.

## 2. Cấu trúc Thư mục Hồ sơ và Ghép Đường dẫn
* **Cấu trúc thực tế trên đĩa**: Các thư mục gói thầu thực tế trên máy tính được phân chia theo năm.
* **Công thức tính đường dẫn cục bộ đầy đủ (`CalculatedLocalPath`)**:
  `[Đường dẫn gốc Local] \ Năm [Năm của gói thầu] \ [Tên thư mục gói thầu]`
  * Ví dụ: `D:\onedrive_hieuna\OneDrive - EVN\Tổ Thẩm định\Năm 2026\Thẩm định 1_hieuna_3`
* **Đồng bộ từ Cloud (OneDrive API)**:
  - Khi đồng bộ hoặc kiểm thử kết nối từ Cloud, hệ thống quét đệ quy:
    1. Lấy danh sách con trực tiếp của thư mục gốc ("Tổ Thẩm định").
    2. Lọc các thư mục con có tên bắt đầu bằng `"Năm "` hoặc `"năm "` (không phân biệt hoa/thường).
    3. Với mỗi thư mục năm, gọi Graph API để lấy danh sách gói thầu con bên trong đó.
    4. Ghép đường dẫn cục bộ cho từng gói thầu bằng cách nối thư mục năm tương ứng.
* **Lưu cấu hình và Tính toán lại đường dẫn cục bộ**:
  - Khi người dùng cập nhật tab User (chỉ thay đổi thư mục gốc cục bộ `LocalRootPath` mà không kết nối Cloud), hệ thống cần dịch chuyển đường dẫn tương đối (bao gồm cả thư mục năm trung gian) từ cấu hình lịch sử sang thư mục gốc mới, tránh việc làm mất cấu trúc thư mục năm.

## 3. Phân quyền Hiển thị & Lọc Hồ sơ (Owner Filtering)
* **Nguyên tắc**: Chỉ hiển thị và ghép đường dẫn cục bộ đối với các hồ sơ thuộc quyền sở hữu của người dùng đang đăng nhập.
* **Logic kiểm tra**: So khớp thuộc tính `Author` trong hồ sơ với tên đăng nhập của hệ thống (`ConfigLoader.CurrentUser`) hoặc Email của người dùng (`UserSettings.UserEmail`):
  - So sánh không phân biệt chữ hoa/thường.
  - Kiểm tra xem Email có bắt đầu bằng hoặc chứa chuỗi `Author` hay không để đảm bảo độ bao phủ.
  - Các hồ sơ không thuộc quyền sẽ bị reset `CalculatedLocalPath` về chuỗi rỗng (`string.Empty`).

## 4. Quy trình làm việc và Quyền hạn sửa đổi của Agent
* **Quyền hạn sửa đổi**: Agent có toàn quyền chỉnh sửa trực tiếp mã nguồn, viết code, sửa đổi tệp tin cấu hình, biên dịch (build), chạy thử nghiệm và thực hiện các lệnh Git (commit, merge, push) theo yêu cầu trực tiếp từ người dùng.
* **Quy trình Lập kế hoạch**:
  - Đối với các thay đổi lớn về kiến trúc hoặc cấu trúc dự án phức tạp, Agent sẽ lập kế hoạch (`implementation_plan.md`) trình người dùng phê duyệt trước khi làm.
  - Đối với các yêu cầu trực tiếp, thay đổi nhỏ, cấu hình, sửa lỗi khẩn cấp hoặc các lệnh Git (như checkout, merge, push), Agent được phép thực thi trực tiếp ngay lập tức để đẩy nhanh tiến độ.

## 5. Quy tắc Tiêm Phụ thuộc (Dependency Injection)
* **Quy định**: Bắt buộc sử dụng cơ chế tiêm phụ thuộc thông qua Constructor (Constructor Injection) cho tất cả các ViewModel, Service và Class nghiệp vụ mới trong dự án.
* **Ràng buộc**: Tuyệt đối không sử dụng mẫu thiết kế Service Locator (như gọi trực tiếp static `App.Services` hoặc `AppServiceProvider` cũ) bên trong các class logic hoặc ViewModel. Mọi phụ thuộc phải được khai báo và tiêm một cách tường minh qua Constructor để phục vụ khả năng mở rộng và viết Unit Test.
