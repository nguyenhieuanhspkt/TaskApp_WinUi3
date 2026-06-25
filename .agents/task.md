# Danh sách công việc: Sửa lỗi compile và ánh xạ Kietnht -> tuank

- `[x]` 1. Sửa lỗi compile và token trong [GraphApiService.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Services/GraphApiService.cs):
  - Thêm `using TaskApp_WinUI3.Helpers;`
  - Nâng cấp `GetAccessTokenSilentAsync` để lọc chính xác tài khoản MSAL của user hiện tại.
- `[x]` 2. Thêm ánh xạ `Kietnht` -> `tuank` trong [TaskListViewModel.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/ViewModels/TaskListViewModel.cs):
  - Trong `IsUserOwnerOfTask`, cho phép `Kietnht` sở hữu các task của `tuank`.
  - Trong `GetDatabaseAuthorForUser`, chuyển đổi `Kietnht` sang `tuank`.
- `[x]` 3. Đồng bộ folder prefix trong [TaskListPage.xaml.cs](file:///d:/TaskApp_kiet/TaskApp_WinUi3/Views/TaskListPage.xaml.cs):
  - Chuyển đổi prefix `Kietnht` thành `tuank` khi khởi tạo hồ sơ thẩm định mới.
- `[x]` 4. Chạy build kiểm tra (`dotnet build`) để đảm bảo không lỗi.
- `[x]` 5. Commit và push thay đổi lên Git, cập nhật `walkthrough.md` trong `.agents`.
