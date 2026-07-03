using System;
using System.Diagnostics;
using System.IO;
using TaskApp_WinUI3.Models; // Đảm bảo namespace này đúng với project của bạn
using TaskApp_WinUI3.Helpers; // Giả định ConfigLoader nằm ở đây

namespace TaskApp_WinUI3.Services
{
    public static class FolderService
    {
        public static (string? Error, string? FullPath) OpenOneDriveFolder(TaskItem selectedTask)
        {
            if (!ConfigLoader.IsOneDriveRunning())
                return ("OneDrive không hoạt động. Vui lòng kiểm tra lại.", null);

            if (selectedTask == null || string.IsNullOrEmpty(selectedTask.Folder))
                return ("Thông tin hồ sơ không hợp lệ.", null);

            string fullPath = string.Empty;

            if (selectedTask.IsPrivate && !string.IsNullOrEmpty(selectedTask.TargetUser))
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                string? privateRoot = userSettings.PrivateRootPath;
                string? privateName = ConfigLoader.GetPrivateNameForUser(selectedTask.TargetUser);
                if (!string.IsNullOrEmpty(privateRoot) && !string.IsNullOrEmpty(privateName))
                {
                    fullPath = Path.Combine(privateRoot, "Năm " + selectedTask.Year, privateName, selectedTask.Folder.TrimStart('\\', '/'));
                }
            }

            if (string.IsNullOrEmpty(fullPath) && !string.IsNullOrEmpty(selectedTask.CalculatedLocalPath))
            {
                fullPath = selectedTask.CalculatedLocalPath;
            }

            if (string.IsNullOrEmpty(fullPath))
            {
                fullPath = SettingsService.GetCalculatedPath(selectedTask.Folder);
            }

            if (string.IsNullOrEmpty(fullPath))
            {
                string? oneDriveRoot = ConfigLoader.GetPathForCurrentUser();
                if (!string.IsNullOrEmpty(oneDriveRoot))
                {
                    fullPath = Path.Combine(oneDriveRoot, "Năm " + selectedTask.Year, selectedTask.Folder.TrimStart('\\', '/'));
                }
            }

            return ExecuteOpenFolder(fullPath);
        }

        private static (string? Error, string? FullPath) ExecuteOpenFolder(string fullPath)
        {
            try
            {
                string cleanPath = Path.GetFullPath(fullPath);

                if (Directory.Exists(cleanPath))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"\"{cleanPath}\"",
                        UseShellExecute = true
                    });
                    return (null, cleanPath);
                }
                else
                {
                    return ("Thư mục không tồn tại", cleanPath);
                }
            }
            catch (Exception ex)
            {
                return ($"Lỗi: {ex.Message}", fullPath);
            }
        }
    }
}