using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public static class ReportService
    {
        public static string GetVaultPath(TaskItem task, string rootFolder)
        {
            string catKey = task.Category;
            string groupId = (task.GroupId ?? "").Trim();

            string finalDate = "";
            task.FinalReport?.TryGetValue("final_report_date", out finalDate);
            string yearVal = finalDate?.Split('/') is { Length: > 0 } parts && parts.Length > 0
                ? parts[^1]
                : task.Year.ToString();

            string catName = catKey switch
            {
                "du_toan" => "Dự toán",
                "dau_thau" => "Đấu thầu",
                "tham_tra" => "Thẩm tra và khác",
                _ => "Thẩm tra và khác"
            };

            string vaultPath = Path.Combine(rootFolder, "Các BC Thẩm định", catName, yearVal);

            if ((catKey == "dau_thau" || catKey == "tham_tra") && !string.IsNullOrEmpty(groupId))
                vaultPath = Path.Combine(vaultPath, $"{yearVal}-{groupId}");

            return vaultPath;
        }

        public static async Task<(bool Success, string Message, string DestPath)> SavePdfToVaultAsync(
            TaskItem task, string sourcePdfPath, string docPrefix, ApiService apiService)
        {
            try
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                string rootFolder = userSettings.LocalRootPath;
                if (string.IsNullOrEmpty(rootFolder))
                    return (false, "Chưa cấu hình đường dẫn thư mục gốc OneDrive cục bộ.", "");

                string vaultPath = GetVaultPath(task, rootFolder);
                string cleanTitle = Regex.Replace(task.Title ?? "Bao_cao", @"[\\/*?:\""<>|]", "-");
                string destFullPath = Path.Combine(vaultPath, $"{docPrefix}{cleanTitle}.pdf");

                Directory.CreateDirectory(vaultPath);
                File.Copy(sourcePdfPath, destFullPath, overwrite: false);

                string nowStr = DateTime.Now.ToString("dd/MM HH:mm");
                task.History.Add($"{nowStr}: Đã lưu PDF vào Kho ({docPrefix}{cleanTitle}.pdf)");

                bool saved = await apiService.UpdateTaskAsync(task);
                if (!saved)
                    return (false, "Không thể lưu lịch sử task.", destFullPath);

                return (true, "Đã lưu file PDF vào Kho lưu trữ thành công!", destFullPath);
            }
            catch (Exception ex)
            {
                return (false, $"Không thể lưu file: {ex.Message}", "");
            }
        }
    }
}
