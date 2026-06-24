# Danh sách công việc triển khai Đăng nhập tương tác MSAL.NET

- [x] Cài đặt thư viện NuGet
    - [x] Cài đặt gói `Microsoft.Identity.Client` vào dự án WinUI 3
- [x] Cập nhật các Dịch vụ và Tiện ích
    - [x] Cập nhật `SettingsService.cs` loại bỏ Client Secret
    - [x] Cập nhật `GraphApiService.cs` tích hợp MSAL.NET lấy Access Token tương tác và ngầm
- [x] Điều chỉnh Giao diện (UI) SettingsPage
    - [x] Sửa `SettingsPage.xaml` loại bỏ PasswordBox và cập nhật nút Đăng nhập
    - [x] Cập nhật `SettingsPage.xaml.cs` tích hợp popup đăng nhập tương tác MSAL.NET
- [x] Điều chỉnh lưu cấu hình linh hoạt
    - [x] Sửa logic kiểm tra dữ liệu đầu vào trong `SettingsPage.xaml.cs` để cho phép lưu riêng Admin/User
- [x] Cấu hình ghép đường dẫn theo cấu trúc thư mục năm
    - [x] Cập nhật `TaskListViewModel.cs` bổ sung subfolder Năm [Year] vào đường dẫn dự phòng
    - [x] Cập nhật `SettingsPage.xaml.cs` quét đệ quy các thư mục năm (Năm 2025, Năm 2026) để tính CalculatedLocalPath đầy đủ
- [x] Xác minh và Kiểm thử
    - [x] Biên dịch dự án thành công
    - [x] Kiểm tra hiển thị màn hình đăng nhập tương tác
    - [x] Kiểm tra cơ chế tự động làm mới Token (Refresh Token) ngầm
