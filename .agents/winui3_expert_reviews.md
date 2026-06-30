# Đánh giá của Chuyên gia: Style, Hiệu năng & Trải nghiệm Người dùng (UX) - TaskApp WinUI 3

Tài liệu này tổng hợp các ý kiến đánh giá chuyên sâu của chuyên gia WinUI 3 về cấu trúc mã nguồn hiện tại, các vấn đề tiềm ẩn về hiệu năng, style viết code và các cơ hội cải thiện trải nghiệm người dùng (UX).

---

## 1. Cải thiện Style code & Kiến trúc MVVM

### A. Tách biệt logic Nghiệp vụ khỏi Code-behind (Views)
* **Thực trạng:** 
  * Trong `TaskListPage.xaml.cs` và `LoginPage.xaml.cs`, code-behind vẫn chứa nhiều logic nghiệp vụ nặng. Ví dụ: Tính toán `nextId` của năm hiện hành, tự động gán username, gọi trực tiếp API quét OneDrive, kiểm tra sự tồn tại của thư mục trên ổ đĩa.
  * Việc này làm vi phạm mô hình MVVM (Model-View-ViewModel), khiến cho View bị phụ thuộc chặt chẽ vào các lớp Helpers/Services và rất khó viết Unit Test độc lập.
* **Đề xuất cải thiện:**
  * Di chuyển toàn bộ các logic tính toán (tính `nextId`, phân giải FolderUrl, đồng bộ dữ liệu lúc đăng nhập) vào trong `TaskListViewModel` hoặc `LoginViewModel` (nếu có).
  * View code-behind chỉ nên làm nhiệm vụ lắng nghe sự kiện của UI (Click, Loaded), hiển thị Dialog và điều hiện hướng (Navigation).

### B. Áp dụng Dependency Injection (DI Container)
* **Thực trạng:**
  * Các dịch vụ như `ApiService`, `GraphApiService`, `LanTransferService` đều được khởi tạo thủ công bằng từ khóa `new` ở khắp nơi (ví dụ: `private readonly ApiService _apiService = new();`).
* **Đề xuất cải thiện:**
  * Tích hợp thư viện DI chuẩn của Microsoft (`Microsoft.Extensions.DependencyInjection`).
  * Đăng ký các Service dưới dạng Singleton hoặc Transient trong `App.xaml.cs` lúc khởi động.
  * Truyền các service này vào ViewModel thông qua Constructor Injection để code sạch hơn, lỏng lẻo hơn (loose coupling).

---

## 2. Tối ưu hóa Hiệu năng (Performance)

### A. Nghẽn cổ chai I/O khi lưu Cấu hình Unpackaged
* **Thực trạng:**
  * Hàm `SetSettingString` ghi cấu hình cục bộ xuống file JSON `local_settings.json` bằng phương thức đồng bộ `File.WriteAllText`.
  * Khi hàm `SaveSettings` được gọi, nó thực hiện liên tiếp 10 lệnh gọi `SetSettingString` (lưu TenantId, ClientId, DriveId, RootFolderId,...). Điều này dẫn đến **10 lần ghi file đồng bộ liên tiếp lên ổ cứng trực tiếp trên luồng giao diện (UI Thread)**. Điều này gây ra hiện tượng giật lag nhẹ (micro-stutter) cho UI.
* **Đề xuất cải thiện:**
  * Tối ưu hóa việc ghi file: Gom tất cả các thay đổi cấu hình vào bộ nhớ đệm cache trước. Chỉ thực hiện ghi file JSON một lần duy nhất ở cuối quá trình thiết lập cấu hình.
  * Sử dụng API bất đồng bộ: Chuyển sang ghi file bất đồng bộ `File.WriteAllTextAsync` để không làm nghẽn UI Thread.

### B. Quản lý Vòng đời Tiến trình Python (Flask)
* **Thực trạng:**
  * Tiến trình Python của Flask server (`transfer_server.py`) được khởi chạy song song. Mặc dù đã có cơ chế Windows Job Object để tự động kếtthuốc tiến trình khi App crash, nhưng trong điều kiện chạy bình thường, việc quản lý bật/tắt thủ công khi chuyển trang cần tối ưu để tránh chiếm dụng cổng mạng 9876.
* **Đề xuất cải thiện:**
  * Thực hiện kiểm tra cổng mạng đang hoạt động trước khi khởi chạy Python server để tránh lỗi đè cổng (Port in use).

---

## 3. Nâng cao Trải nghiệm Người dùng (UX)

### A. Thiếu Trạng thái Tải dữ liệu (Loading/Busy State)
* **Thực trạng:**
  * Khi người dùng nhấn nút thêm mới hồ sơ thẩm định hoặc khi danh sách nạp hơn 300 hồ sơ cục bộ, giao diện có thể bị khựng lại trong tích tắc mà không hiển thị trạng thái chờ đợi nào cho người dùng.
* **Đề xuất cải thiện:**
  * Thêm thuộc tính `IsBusy` (bool) vào `TaskListViewModel`.
  * Trực quan hóa thuộc tính này trên XAML bằng một thanh `ProgressBar` (chạy vô tăng - Indeterminate) ở phía đầu danh sách hồ sơ để người dùng biết hệ thống đang xử lý dữ liệu.

### B. Trải nghiệm chọn Thư mục OneDrive cục bộ
* **Thực trạng:**
  * Trang `SettingsPage` yêu cầu người dùng nhập đường dẫn OneDrive cục bộ bằng cách gõ tay đường dẫn (TextBox). Việc này dễ dẫn đến gõ sai ký tự, thiếu dấu gạch chéo hoặc sai định dạng.
* **Đề xuất cải thiện:**
  * Sử dụng thư viện `FolderPicker` của Windows để mở hộp thoại đồ họa chọn thư mục trực quan. Người dùng chỉ việc click chuột chọn thư mục và App tự động lấy đường dẫn chính xác.
