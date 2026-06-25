# Walkthrough - Chuyển đổi sang Đăng nhập tương tác & Lưu cấu hình linh hoạt

Tài liệu này tổng hợp các thay đổi đã thực hiện và hướng dẫn kiểm thử các tính năng mới trên ứng dụng WinUI 3.

## Các Thay đổi đã thực hiện

### 1. Cài đặt Thư viện NuGet
* **[TaskApp_WinUI3.csproj](file:///d:/WinUI3/TaskApp_WinUI3.csproj)**: Đã thêm tham chiếu gói thư viện chính thức từ Microsoft:
  ```xml
  <PackageReference Include="Microsoft.Identity.Client" Version="4.61.3" />
  ```

### 2. Loại bỏ Client Secret & Cập nhật UI SettingsPage
* **[SettingsPage.xaml](file:///d:/WinUI3/Views/SettingsPage.xaml)**: 
  * Loại bỏ trường nhập `Client Secret` (PasswordBox) khỏi giao diện cấu hình Admin.
  * Đổi tên nút từ "Kiểm tra kết nối" thành **"Đăng nhập tài khoản"** có biểu tượng user (`&#xE77B;`).
* **[SettingsPage.xaml.cs](file:///d:/WinUI3/Views/SettingsPage.xaml.cs)**:
  * Loại bỏ logic lưu/tải `Client Secret` thông qua `PasswordVault`.
  * Hàm `OnTestConnectionClick` (khi nhấn Đăng nhập tài khoản) và `OnSaveClick` sẽ lấy Window Handle (`hWnd`) của ứng dụng để làm cha cho popup Microsoft.
  * Sử dụng phương thức `GetAccessTokenAsync` của `GraphApiService` để kích hoạt popup đăng nhập tương tác của Microsoft.
  * **Tách biệt kiểm tra hợp lệ lưu trữ Admin/User (Lưu cấu hình linh hoạt)**: Khi nhấn nút **Lưu & Đồng bộ**, ứng dụng không bắt buộc điền cả 2 Tab nữa:
    * Nếu chỉ điền cấu hình Admin: ứng dụng lưu cấu hình Admin và quét OneDrive Cloud bình thường, đường dẫn local (`CalculatedLocalPath`) tạm thời để trống.
    * Nếu chỉ điền cấu hình User: ứng dụng chỉ lưu thông số User và tự động tính toán lại đường dẫn cục bộ cho các thư mục đã quét trước đó.
    * Chỉ báo lỗi nếu người dùng không điền thông tin vào bất kỳ tab nào.

### 3. Tích hợp Thư viện MSAL.NET & Quản lý Cache
* **[GraphApiService.cs](file:///d:/WinUI3/Services/GraphApiService.cs)**:
  * Khởi tạo `PublicClientApplication` tích hợp xác thực của Microsoft.
  * Cấu hình lưu trữ Token Cache tự động xuống tệp tin cục bộ `msal_cache.bin` trong thư mục `LocalFolder` của ứng dụng qua cơ chế tuần tự hóa `SerializeMsalV3` và `DeserializeMsalV3`.
  * Hàm `GetAccessTokenAsync` hoạt động theo hai giai đoạn:
    1. **Đăng nhập ngầm (Silent)**: Nếu người dùng đã đăng nhập trước đó và tệp cache tồn tại, MSAL sẽ tự động lấy token ngầm (hoặc dùng Refresh Token tự động làm mới Access Token) mà không hiện popup.
    2. **Đăng nhập tương tác (Interactive)**: Nếu chưa đăng nhập hoặc token cache không hợp lệ (hoặc bấm nút Đăng nhập thủ công), popup Microsoft Account sẽ hiện lên yêu cầu người dùng nhập email và mật khẩu.

### 4. Chế độ dự phòng ngoại tuyến (Offline Mode) & Khắc phục lỗi ép kiểu JSON
* **[ApiService.cs](file:///d:/WinUI3/Services/ApiService.cs)**:
  * Đặt luồng gọi Backend API `/api/tasks` vào khối `try-catch`.
  * Nếu bắt được lỗi kết nối (Backend Python chưa chạy), ứng dụng sẽ tự động chuyển sang chế độ **Offline** bằng cách gọi phương thức `LoadTasksFromLocalJson()`.
  * Phương thức `LoadTasksFromLocalJson` sẽ tự động tìm kiếm thư mục OneDrive của User (đọc từ Settings hoặc dự phòng ConfigLoader), tìm đọc các tệp `tasks.json` từ thư mục `Năm 2025/TaskApp/tasks.json` và `Năm 2026/TaskApp/tasks.json`, deserialize dữ liệu và merge chúng lại. Danh sách sau đó được sắp xếp theo Năm giảm dần, ID giảm dần đồng bộ cấu trúc hiển thị của Backend.
  * **Sửa lỗi ép kiểu JSON (CS0246 / JsonException)**: Khi đọc tệp `tasks.json` từ OneDrive, một số trường số nguyên (như `year` hoặc `id`) có thể bị lưu dưới dạng chuỗi kí tự (ví dụ: `"year": "2026"` thay vì `2026`). Tôi đã cấu hình thêm `NumberHandling = JsonNumberHandling.AllowReadingFromString` trong `JsonSerializerOptions` để tự động chuyển đổi dữ liệu số dạng chuỗi một cách an toàn mà không gây crash hay trả về `0 hồ sơ`.

### 5. Tích hợp MVVM & Phân quyền User
* **[TaskItem.cs](file:///d:/WinUI3/Models/TaskItem.cs)**: Thêm thuộc tính `CalculatedLocalPath` được đánh dấu `[JsonIgnore]` để lưu trữ đường dẫn thư mục cục bộ của Task.
* **[FoldersUpdatedMessage.cs](file:///d:/WinUI3/Messages/FoldersUpdatedMessage.cs)**: Định nghĩa lớp thông điệp cập nhật dữ liệu thư mục qua `WeakReferenceMessenger`.
* **[TaskListViewModel.cs](file:///d:/WinUI3/ViewModels/TaskListViewModel.cs)**:
  * Đăng ký lắng nghe `FoldersUpdatedMessage` từ SettingsPage.
  * Viết phương thức `UpdateTaskPaths` thực hiện lọc thư mục: Chỉ xử lý các thư mục thuộc sở hữu/phân quyền hiển thị của User hiện tại (so sánh `Author` của Task với tên User hoặc Email).
  * Ghép chuỗi với thư mục OneDrive local của User để tính toán `CalculatedLocalPath` và tự động cập nhật lên giao diện.
  * Tự động gọi `UpdateTaskPaths` sau khi load Task từ FastAPI Backend (hoặc khi nạp ngoại tuyến từ JSON).

### 6. Quét đệ quy thư mục Năm (Năm 2025, Năm 2026)
* **[SettingsPage.xaml.cs](file:///d:/WinUI3/Views/SettingsPage.xaml.cs)**:
  * Cập nhật `OnSaveClick` và `OnTestConnectionClick` để quét đệ quy các thư mục năm. Khi quét thư mục gốc, hệ thống lọc ra các thư mục con có tên bắt đầu bằng `"Năm "` (không phân biệt chữ hoa/thường) và tiếp tục gọi Graph API quét danh sách các gói thầu bên trong đó.
  * Ghép đường dẫn cục bộ hoàn chỉnh dạng `[LocalRootPath] \ Năm [Year] \ [Tên thư mục gói thầu]` và lưu vào ánh xạ cấu hình.
  * Cải tiến logic cập nhật cấu hình User (khi không điền Admin): Tự động phát hiện cấu hình thư mục cũ để chuyển đổi chính xác phần đường dẫn tương đối (bao gồm cả thư mục năm) sang thư mục gốc cục bộ mới mà không bị mất cấu trúc thư mục năm.

### 7. Hiển thị thông tin Tác giả và Nút mở thư mục OneDrive
* **[TaskItem.cs](file:///d:/WinUI3/Models/TaskItem.cs)**: Bổ sung thuộc tính `StatusText` tự động chuyển đổi mã trạng thái (`doing`, `sent`, `done`) sang tiếng Việt trực quan.
* **[TaskListPage.xaml.cs](file:///d:/WinUI3/Views/TaskListPage.xaml.cs)**: Bổ sung phương thức sự kiện `OnOpenFolderClick` để kích hoạt mở thư mục cục bộ của gói thầu khi người dùng nhấn nút biểu tượng thư mục.
* **[TaskListPage.xaml](file:///d:/WinUI3/Views/TaskListPage.xaml)**:
  * Loại bỏ các giá trị tĩnh (Mock data) của các nhãn trên thẻ Task, chuyển sang liên kết dữ liệu động bằng `x:Bind` (như `Category`, `GroupId`, `StartDate`, `Deadline`, `Author`, và `StatusText`).
  * Bổ sung StackPanel chứa thông tin tác giả/người thực hiện với icon `&#xE77B;` (User) bên cạnh Ngày tháng và Hạn chót.
  * Tích hợp thêm nút bấm biểu tượng Thư mục (`&#xE8B7;`) và liên kết sự kiện Click của nút đó với hàm mở thư mục.
  * Thiết lập `ContextFlyout` trên viền của từng thẻ để hỗ trợ nhấn chuột phải hiển thị Menu thao tác nhanh. Đồng thời thêm MenuFlyout khi nhấp chuột trái vào nút `...` (More).

### 8. Ghi nhớ Cache Admin & Ngăn chặn Ghi đè cấu hình trống
* **[SettingsPage.xaml.cs](file:///d:/WinUI3/Views/SettingsPage.xaml.cs)**:
  * Cải tiến `OnSaveClick` để gộp dữ liệu cấu hình thông minh: Nếu ô nhập trên giao diện bị để trống (chẳng hạn như khi User cập nhật thông tin mà không nhập lại tab Admin), hệ thống sẽ tự động giữ lại giá trị đã lưu trước đó thay vì ghi đè bằng chuỗi rỗng.
  * Thiết lập luồng kiểm tra thay đổi (`isAdminModified`) và chỉ kích hoạt đồng bộ Cloud và hiện popup đăng nhập khi có sự thay đổi thực sự trong thông số Admin hoặc chưa từng có dữ liệu quét trước đó. Điều này giúp User sửa đổi đường dẫn cục bộ nhanh chóng mà không cần đăng nhập lại tài khoản Admin.

### 9. Trạng thái Kết nối Hệ thống (Online / Offline Indicator)
* **[ApiService.cs](file:///d:/WinUI3/Services/ApiService.cs)**: Thêm thuộc tính `IsOffline` để lưu trữ kết quả kết nối đến Backend SQLite.
* **[TaskListViewModel.cs](file:///d:/WinUI3/ViewModels/TaskListViewModel.cs)**: Đọc trạng thái kết nối từ ApiService sau khi tải dữ liệu và lưu lại thông qua thuộc tính `IsOffline`.
* **[TaskListPage.xaml](file:///d:/WinUI3/Views/TaskListPage.xaml)**: Gán `x:Name="SystemStatusIcon"` và `x:Name="SystemStatusText"` vào vòng tròn màu và nhãn chữ của khối Trạng thái Hệ thống (ở góc dưới bên trái).
* **[TaskListPage.xaml.cs](file:///d:/WinUI3/Views/TaskListPage.xaml.cs)**: Viết phương thức `UpdateSystemStatusUI` tự động cập nhật màu sắc và nội dung trạng thái dựa trên kết quả nạp dữ liệu (Xanh lá / "Đồng bộ ổn định (Online)" khi Online, Vàng cam / "Ngoại tuyến (Offline)" khi Offline).

---

## Hướng dẫn Kiểm thử Thực tế (Manual Verification)

Bác vui lòng chạy ứng dụng WinUI 3 và kiểm tra các kịch bản sau:

1. **Kiểm tra Popup Đăng nhập**:
   * Khởi chạy ứng dụng WinUI 3 và vào trang Cài đặt.
   * Tại tab Admin, nhập Tenant ID, Client ID, Drive ID, Root Folder ID.
   * Nhấn nút **Đăng nhập tài khoản**.
   * Xác nhận cửa sổ đăng nhập Microsoft chuẩn hiển thị (hỗ trợ nhập email, mật khẩu và xác thực hai lớp MFA/OTP của EVN).
   * Thực hiện đăng nhập thành công. Xác nhận ứng dụng báo thành công và hiển thị số lượng thư mục OneDrive quét được.

2. **Kiểm tra Lưu cấu hình linh hoạt (Tách biệt Admin/User)**:
   * Xóa toàn bộ các trường ở tab User (để trống).
   * Nhấn **Lưu & Đồng bộ** ở tab Admin (đã điền đủ).
   * Xác nhận ứng dụng cho phép lưu cấu hình Admin thành công và quay lại màn hình danh sách mà không báo lỗi "Vui lòng nhập đầy đủ...".
   * Sau đó vào lại Cài đặt, chỉ nhập đường dẫn và Email ở Tab User (để trống hoặc giữ nguyên Admin), nhấn **Lưu & Đồng bộ**. Xác nhận hệ thống cập nhật đường dẫn cục bộ thành công.

3. **Kiểm tra Tính năng Đăng nhập 1 lần**:
   * Sau khi đăng nhập thành công lần đầu và lưu cấu hình, bác tắt hoàn toàn ứng dụng WinUI 3 đi.
   * Khởi động lại ứng dụng.
   * Vào lại phần Settings hoặc thực hiện đồng bộ, xác nhận ứng dụng tự động kết nối ngầm, nạp và đồng bộ danh sách thư mục OneDrive mà không hiển thị lại bất kỳ cửa sổ popup đăng nhập nào.

4. **Kiểm tra Chế độ Offline (Tải JSON cục bộ)**:
   * **Tắt Backend Python** (đảm bảo Backend không hoạt động).
   * Khởi chạy ứng dụng WinUI 3 và đăng nhập.
   * Xác nhận ứng dụng tự động phát hiện lỗi backend và nạp dữ liệu từ các file `tasks.json` cục bộ thuộc thư mục OneDrive của User hiện tại.
   * Kiểm tra danh sách hiển thị mượt mà trên màn hình chính đúng theo các năm và hiển thị đầy đủ hồ sơ (kể cả các hồ sơ có trường năm ở dạng chuỗi như ID 122).

5. **Kiểm tra Mở thư mục cục bộ của gói thầu với thư mục Năm**:
   * Quay lại màn hình chính của ứng dụng.
   * Nhấn chuột phải hoặc chọn mở thư mục của một gói thầu thuộc Năm 2026.
   * Xác nhận thư mục được mở trên Windows Explorer đúng cấu trúc thư mục con có thư mục năm ở giữa, ví dụ: `D:\onedrive_hieuna\OneDrive - EVN\Tổ Thẩm định\Năm 2026\Thẩm định 1_hieuna_3`.

6. **Kiểm tra Hiển thị Tác giả & Nút thư mục nhanh**:
   * Trên danh sách thẻ hồ sơ, xác nhận thông tin Tác giả (Author) hiển thị rõ ràng bên cạnh ngày bắt đầu và hạn chót.
   * Xác nhận xuất hiện nút bấm biểu tượng Thư mục bên cạnh nút `...`.
   * Khi nhấp vào nút biểu tượng Thư mục, hệ thống sẽ mở trực tiếp Windows Explorer đến đúng thư mục cục bộ tương ứng của gói thầu đó.
   * Nhấp chuột trái vào nút `...` hoặc nhấp chuột phải vào thẻ để hiển thị menu ngữ cảnh đầy đủ các chức năng (Mở thư mục OneDrive, Đánh dấu hoàn thành, Chỉnh sửa, Xóa).

7. **Kiểm tra Ghi nhớ Cache Admin & Tránh ghi đè**:
   * Điền đầy đủ thông tin Admin và User thành công.
   * Vào lại trang Settings, xoá trắng toàn bộ tab Admin, chỉ sửa đổi nội dung tab User rồi bấm **Lưu & Đồng bộ**.
   * Xác nhận ứng dụng lưu thành công mà không bắt buộc hiện popup đăng nhập lại.
   * Vào lại trang Settings một lần nữa, xác nhận các thông tin tab Admin đã được tự động khôi phục và giữ nguyên đúng như bản lưu cũ trong cache cục bộ mà không bị mất hay bị ghi đè thành chuỗi rỗng.

8. **Kiểm tra Trạng thái Kết nối Hệ thống (Online / Offline Indicator)**:
   * Khi Backend Python (FastAPI) đang chạy, khởi chạy ứng dụng. Xác nhận biểu tượng vòng tròn ở góc dưới bên trái có màu **Xanh lá** và ghi chữ **"Đồng bộ ổn định (Online)"**.
   * Khi Backend Python tắt, khởi chạy ứng dụng. Xác nhận biểu tượng vòng tròn chuyển sang màu **Vàng cam** và ghi chữ **"Ngoại tuyến (Offline)"** thể hiện rõ ứng dụng đang nạp dữ liệu từ file json cục bộ.
