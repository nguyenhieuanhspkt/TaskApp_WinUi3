using System;
using System.IO;
using System.Threading.Tasks;
using System.Diagnostics;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TaskApp_WinUI3.Helpers
{
    public static class MockDeleteTest
    {
        public static async Task RunTest(string targetFolderLocalPath, string testUsername, bool requestDeletePermanently)
        {
            Debug.WriteLine("\n=== [MOCK DELETE TEST] BẮT ĐẦU KIỂM THỬ ===");
            Debug.WriteLine($"Thư mục cần test: {targetFolderLocalPath}");
            Debug.WriteLine($"User giả lập: {testUsername}");
            Debug.WriteLine($"Yêu cầu xóa vĩnh viễn: {requestDeletePermanently}");

            try
            {
                // 1. Kiểm tra sự tồn tại của folder
                if (!Directory.Exists(targetFolderLocalPath))
                {
                    Debug.WriteLine($"[LỖI TEST] Thư mục không tồn tại trên đĩa: {targetFolderLocalPath}");
                    Debug.WriteLine("Hãy tạo thư mục này trước khi chạy test.");
                    return;
                }

                // 2. Trích xuất tên folder và năm từ đường dẫn
                string folderName = Path.GetFileName(targetFolderLocalPath);
                string? parentDir = Path.GetDirectoryName(targetFolderLocalPath);
                string yearDirName = Path.GetFileName(parentDir ?? ""); // Ví dụ: "Năm 2026"
                int year = DateTime.Now.Year;
                if (yearDirName.StartsWith("Năm ") && int.TryParse(yearDirName.Replace("Năm ", ""), out int parsedYear))
                {
                    year = parsedYear;
                }

                Debug.WriteLine($"Phân tích: FolderName = '{folderName}', Year = {year}");

                // 3. Khởi tạo ApiService & TaskService giả lập
                var apiService = App.Services.GetRequiredService<ApiService>();
                
                // Lưu lại User hiện tại để khôi phục sau khi test xong
                string originalUser = ConfigLoader.CurrentUser;
                ConfigLoader.CurrentUser = testUsername;

                var taskService = new TaskService(apiService, testUsername, year);

                // 4. Tạo Task Item giả lập trỏ tới folder này
                var testTask = new TaskItem
                {
                    Id = 9999, // ID ảo để test
                    Year = year,
                    Folder = folderName,
                    Title = "Hồ sơ Mock Test Xóa",
                    Status = "done", // Giả lập trạng thái đã HOÀN THÀNH
                    Author = "hieuna", // Author trùng với hieuna
                    IsPrivate = false
                };

                // 5. Kiểm tra quyền CanModify
                bool canModify = taskService.CanModify(testTask);
                bool isAdmin = taskService.IsAdmin;
                Debug.WriteLine($"Quyền Admin của '{testUsername}': {isAdmin}");
                Debug.WriteLine($"Quyền xóa/sửa (CanModify) của '{testUsername}' đối với task DONE: {canModify}");

                if (!canModify)
                {
                    Debug.WriteLine($"[KẾT QUẢ] User '{testUsername}' BỊ CHẶN KHÔNG CHO XÓA (Đúng thiết kế phân quyền).");
                    ConfigLoader.CurrentUser = originalUser;
                    return;
                }

                // 6. Kiểm tra xem folder có trống hay không
                bool isFolderEmpty = taskService.IsFolderEmpty(testTask);
                Debug.WriteLine($"Thư mục trống (bỏ qua file hệ thống): {isFolderEmpty}");

                // 7. Thực thi thử nghiệm xóa
                Debug.WriteLine("Đang gọi TaskService.DeleteTaskAsync...");
                var (success, message) = await taskService.DeleteTaskAsync(testTask, requestDeletePermanently);

                Debug.WriteLine($"[KẾT QUẢ XÓA] Thành công: {success}. Thông báo: {message}");

                // Xác thực trên đĩa cứng
                bool folderExistsNow = Directory.Exists(targetFolderLocalPath);
                bool deletedFolderExists = Directory.Exists(targetFolderLocalPath + "_đã xóa");
                Debug.WriteLine($"Trạng thái đĩa sau test:");
                Debug.WriteLine($"  - Thư mục gốc còn tồn tại? {folderExistsNow}");
                Debug.WriteLine($"  - Thư mục '_đã xóa' có tồn tại? {deletedFolderExists}");

                // Khôi phục lại user
                ConfigLoader.CurrentUser = originalUser;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LỖI HỆ THỐNG TEST] {ex.Message}");
            }
            Debug.WriteLine("=== [MOCK DELETE TEST] KẾT THÚC KIỂM THỬ ===\n");
        }
    }
}
