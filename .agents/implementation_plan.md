# Kế hoạch điều chỉnh: Ghép đường dẫn cục bộ theo cấu trúc thư mục năm

Tài liệu này mô tả phương án sửa đổi việc tính toán đường dẫn cục bộ (`CalculatedLocalPath`) để phù hợp với cấu trúc thư mục thực tế trên ổ đĩa của bác, bao gồm thêm thư mục trung gian đại diện cho năm (ví dụ: `Năm 2025`, `Năm 2026`).

## User Review Required

> [!IMPORTANT]
> * **Cấu trúc đường dẫn đầy đủ**: 
>   Đường dẫn đầy đủ để mở một thư mục cục bộ của gói thầu là:
>   `[Đường dẫn gốc Local] + \Năm [Năm của gói thầu] + \[Tên thư mục gói thầu]`
>   Ví dụ: `D:\onedrive_hieuna\OneDrive - EVN\Tổ Thẩm định\Năm 2026\Thẩm định 1_hieuna_3`

## Proposed Changes

Chúng ta sẽ thực hiện sửa đổi các thành phần sau:

### [1] Điều chỉnh Quét Graph API và Ghép đường dẫn

#### [MODIFY] [SettingsPage.xaml.cs](file:///d:/WinUI3/Views/SettingsPage.xaml.cs)
* Cập nhật phương thức `OnSaveClick` và `OnTestConnectionClick`:
  * Quét danh sách con của thư mục gốc ("Tổ Thẩm định").
  * Tìm các thư mục con có tên bắt đầu bằng `"Năm "` (như `"Năm 2025"`, `"Năm 2026"`).
  * Với mỗi thư mục năm tìm thấy, tiếp tục gọi Graph API để quét danh sách các thư mục con bên trong nó.
  * Ghép chuỗi logic để tính toán `CalculatedLocalPath` theo cấu trúc:
    `[LocalRootPath]` + `\Năm [Năm]` + `\[Tên thư mục gói thầu]`
  * Ví dụ:
    ```csharp
    string calculatedPath = Path.Combine(localRootPath, yearFolder.Name, cleanedSubFolderName);
    ```

---

### [2] Điều chỉnh Logic Đồng bộ MVVM

#### [MODIFY] [TaskListViewModel.cs](file:///d:/WinUI3/ViewModels/TaskListViewModel.cs)
* Cập nhật hàm `UpdateTaskPaths`:
  * Đối với phần dự phòng (fallback) tự động ghép thủ công, thêm thư mục trung gian `"Năm " + task.Year`:
    ```csharp
    task.CalculatedLocalPath = System.IO.Path.Combine(localRoot, "Năm " + task.Year, task.Folder);
    ```

---

## Verification Plan

### Hướng dẫn kiểm thử
1. Đăng nhập ứng dụng WinUI 3.
2. Vào Settings, nhấp **Đăng nhập tài khoản** để chạy đồng bộ.
3. Quay lại màn hình chính, nhấp chuột phải chọn **Mở thư mục OneDrive** của một gói thầu năm 2026.
4. Xác nhận thư mục được mở chính xác có chứa `Năm 2026` trong đường dẫn (ví dụ: `...\Tổ Thẩm định\Năm 2026\Thẩm định 1_hieuna_3`).
