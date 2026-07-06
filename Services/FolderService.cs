using System;
using System.Diagnostics;
using System.IO;
using TaskApp_WinUI3.Models; // Đảm bảo namespace này đúng với project của bạn
using TaskApp_WinUI3.Helpers; // Giả định ConfigLoader nằm ở đây

namespace TaskApp_WinUI3.Services
{
    public static class FolderService
    {
        public static string ResolveFolderPath(TaskItem task)
        {
            if (task == null || string.IsNullOrEmpty(task.Folder))
                return string.Empty;

            string fullPath = string.Empty;

            if (task.IsPrivate && !string.IsNullOrEmpty(task.TargetUser))
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                string? privateRoot = userSettings.PrivateRootPath;
                if (!string.IsNullOrEmpty(privateRoot))
                {
                    fullPath = ConfigLoader.BuildPrivateTaskPath(privateRoot, task.Year, task.Folder.TrimStart('\\', '/'), task.TargetUser)
                              ?? Path.Combine(privateRoot, "Năm " + task.Year, task.Folder.TrimStart('\\', '/'));
                }
            }

            if (string.IsNullOrEmpty(fullPath) && !string.IsNullOrEmpty(task.CalculatedLocalPath))
            {
                fullPath = task.CalculatedLocalPath;
            }

            if (string.IsNullOrEmpty(fullPath))
            {
                fullPath = SettingsService.GetCalculatedPath(task.Folder);
            }

            if (string.IsNullOrEmpty(fullPath))
            {
                string? oneDriveRoot = ConfigLoader.GetPathForCurrentUser();
                if (!string.IsNullOrEmpty(oneDriveRoot))
                {
                    fullPath = Path.Combine(oneDriveRoot, "Năm " + task.Year, task.Folder.TrimStart('\\', '/'));
                }
            }

            return fullPath;
        }

        public static (string? Error, string? FullPath) OpenOneDriveFolder(TaskItem selectedTask)
        {
            if (!ConfigLoader.IsOneDriveRunning())
                return ("OneDrive không hoạt động. Vui lòng kiểm tra lại.", null);

            if (selectedTask == null || string.IsNullOrEmpty(selectedTask.Folder))
                return ("Thông tin hồ sơ không hợp lệ.", null);

            string fullPath = ResolveFolderPath(selectedTask);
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