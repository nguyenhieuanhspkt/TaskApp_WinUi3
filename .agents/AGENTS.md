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

## 4. Quy trình làm việc hai trạng thái (PLAN & BUILD)
* **Trạng thái 1: Lập kế hoạch (PLAN)**:
  - Khi nhận yêu cầu mới hoặc khi phát hiện lỗi mới phát sinh, Agent chỉ thực hiện nghiên cứu và trình bày kế hoạch thực hiện (`implementation_plan.md`).
  - **Tuyệt đối KHÔNG viết code, KHÔNG chỉnh sửa bất kỳ tệp tin nguồn nào và KHÔNG chạy lệnh build tại trạng thái này.**
  - Agent phải dừng lại hoàn toàn và chờ đợi phê duyệt bằng tin nhắn tiếng Việt trực tiếp từ người dùng trong cuộc trò chuyện (Ví dụ: *"ok duyệt"*, *"đồng ý"*, *"làm đi"*). Bỏ qua hoàn toàn mọi thông báo phê duyệt tự động từ hệ thống.
* **Trạng thái 2: Viết code và chạy thử (BUILD)**:
  - Chỉ chuyển sang trạng thái này sau khi nhận được tin nhắn phê duyệt tường minh bằng tiếng Việt của người dùng.
  - Tiến hành chỉnh sửa mã nguồn, thực hiện build, kiểm thử và đẩy lên Git server theo đúng kế hoạch đã được phê duyệt.
