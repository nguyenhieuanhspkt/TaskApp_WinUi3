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

            // Ưu tiên 1: Lấy trực tiếp từ thuộc tính CalculatedLocalPath của TaskItem
            if (!string.IsNullOrEmpty(selectedTask.CalculatedLocalPath))
            {
                fullPath = selectedTask.CalculatedLocalPath;
            }
            // Ưu tiên 2: Truy vấn từ SettingsService theo tên Folder
            else
            {
                fullPath = SettingsService.GetCalculatedPath(selectedTask.Folder);
            }

            // Ưu tiên 3 (Dự phòng): Nếu cả hai đều trống thì fallback về cơ chế cũ dùng ConfigLoader
            if (string.IsNullOrEmpty(fullPath))
            {
                string? oneDriveRoot = ConfigLoader.GetPathForCurrentUser();
                if (string.IsNullOrEmpty(oneDriveRoot))
                {
                    Debug.WriteLine($"[ERROR] Không tìm thấy cấu hình đường dẫn cho user: {ConfigLoader.CurrentUser}");
                    return;
                }

                string yearStr = "Năm " + selectedTask.Year.ToString();
                fullPath = Path.Combine(oneDriveRoot, yearStr, selectedTask.Folder.TrimStart('\\', '/'));
            }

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
                Debug.WriteLine($"[LOG] Đang cố gắng mở: {fullPath}");

                if (Directory.Exists(fullPath))
                {
                    // Thêm dấu ngoặc kép để Windows xử lý chính xác đường dẫn có khoảng trắng
                    string argument = $"\"{fullPath}\"";

                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe", // Gọi thẳng explorer.exe cho ổn định
                        Arguments = argument,
                        UseShellExecute = true
                    });
                }
                else
                {
                    Debug.WriteLine($"[ERROR] Thư mục không tồn tại: {fullPath}");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[EXCEPTION] Lỗi khi mở thư mục: {ex.Message}");
            }
        }
    }
}