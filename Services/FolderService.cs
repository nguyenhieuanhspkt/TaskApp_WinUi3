using System;
using System.Diagnostics;
using System.IO;
using TaskApp_WinUI3.Models; // Đảm bảo namespace này đúng với project của bạn
using TaskApp_WinUI3.Helpers; // Giả định ConfigLoader nằm ở đây

namespace TaskApp_WinUI3.Services
{
    public static class FolderService
    {
        /// <summary>
        /// Logic chính để xử lý và mở thư mục OneDrive của hồ sơ
        /// </summary>
        public static void OpenOneDriveFolder(TaskItem selectedTask)
        {
            // 1. Kiểm tra trạng thái hệ thống
            if (!ConfigLoader.IsOneDriveRunning())
            {
                Debug.WriteLine("[ERROR] Không thể mở thư mục: OneDrive không hoạt động.");
                return;
            }

            if (selectedTask == null || string.IsNullOrEmpty(selectedTask.Folder))
            {
                Debug.WriteLine("[ERROR] Task hoặc đường dẫn folder không hợp lệ.");
                return;
            }

            // 2. Lấy cấu hình và kết hợp đường dẫn
            string fullPath = string.Empty;
            string source = "NONE"; // Biến này sẽ lưu tên ưu tiên đã chọn

            // 1. Private Task
            if (selectedTask.IsPrivate && !string.IsNullOrEmpty(selectedTask.TargetUser))
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                string? privateRoot = userSettings.PrivateRootPath;
                string? privateName = ConfigLoader.GetPrivateNameForUser(selectedTask.TargetUser);
                if (!string.IsNullOrEmpty(privateRoot) && !string.IsNullOrEmpty(privateName))
                {
                    fullPath = Path.Combine(privateRoot, "Năm " + selectedTask.Year, privateName, selectedTask.Folder.TrimStart('\\', '/'));
                    source = "Priority 1 (Private)";
                }
            }

            // 2. CalculatedLocalPath
            if (string.IsNullOrEmpty(fullPath) && !string.IsNullOrEmpty(selectedTask.CalculatedLocalPath))
            {
                fullPath = selectedTask.CalculatedLocalPath;
                source = "Priority 2 (CalculatedLocalPath)";
            }

            // 3. SettingsService
            if (string.IsNullOrEmpty(fullPath))
            {
                fullPath = SettingsService.GetCalculatedPath(selectedTask.Folder);
                if (!string.IsNullOrEmpty(fullPath)) source = "Priority 3 (SettingsService)";
            }

            // 4. Fallback (ConfigLoader)
            if (string.IsNullOrEmpty(fullPath))
            {
                string? oneDriveRoot = ConfigLoader.GetPathForCurrentUser();
                if (!string.IsNullOrEmpty(oneDriveRoot))
                {
                    fullPath = Path.Combine(oneDriveRoot, "Năm " + selectedTask.Year, selectedTask.Folder.TrimStart('\\', '/'));
                    source = "Priority 4 (Fallback/ConfigLoader)";
                }
            }

            // Debug kết quả chọn ưu tiên
            Debug.WriteLine($"[LOG] Đã quyết định chọn path theo: {source}");
            Debug.WriteLine($"[LOG] Path cuối cùng: {fullPath}");

            // 3. Thực thi mở thư mục
            ExecuteOpenFolder(fullPath);
        }

        /// <summary>
        /// Hàm nội bộ thực hiện lệnh gọi Explorer
        /// </summary>
        private static void ExecuteOpenFolder(string fullPath)
        {
            try
            {
                // 1. Chuẩn hóa đường dẫn: Path.GetFullPath giúp xử lý '..' hoặc các dấu phân cách thừa
                // và tự động chuyển đổi sang định dạng chuẩn của Windows
                string cleanPath = Path.GetFullPath(fullPath);

                Debug.WriteLine($"[LOG] Đang chuẩn hóa và mở: {cleanPath}");

                if (Directory.Exists(cleanPath))
                {
                    // 2. Sử dụng ProcessStartInfo với FileExplorer
                    // Việc truyền argument trong ngoặc kép là bắt buộc để tránh lỗi với thư mục có khoảng trắng
                    ProcessStartInfo startInfo = new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"\"{cleanPath}\"", // Sử dụng chuỗi nội suy để bao ngoặc kép
                        UseShellExecute = true
                    };

                    Process.Start(startInfo);
                }
                else
                {
                    // Debug lỗi chi tiết hơn nếu không tồn tại
                    Debug.WriteLine($"[ERROR] Thư mục không tồn tại (đã chuẩn hóa): {cleanPath}");
                }
            }
            catch (Exception ex)
            {
                // Ghi log chi tiết lỗi để dễ debug trên máy cơ quan/máy nhà
                Debug.WriteLine($"[EXCEPTION] Lỗi không mong muốn khi mở thư mục '{fullPath}': {ex.Message}");
            }
        }
    }
}