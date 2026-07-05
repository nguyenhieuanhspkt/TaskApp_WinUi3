using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;
using MiniSoftware;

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

        public static async Task<(bool Success, string Message, string FilePath)> ExportWordReportAsync(TaskItem task)
        {
            try
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                string rootFolder = userSettings.LocalRootPath;
                if (string.IsNullOrEmpty(rootFolder))
                    return (false, "Chưa cấu hình đường dẫn thư mục gốc OneDrive cục bộ.", "");

                string templatePath = Path.Combine(rootFolder, $"Năm {task.Year}", "TaskApp", "Mẫu 01_TTD - Winui3.docx");
                if (!File.Exists(templatePath))
                    return (false, $"Không tìm thấy file mẫu Word tại {templatePath}", "");

                string taskPath = Path.Combine(rootFolder, $"Năm {task.Year}", task.Folder ?? "");
                Directory.CreateDirectory(taskPath);

                string safeTitle = task.Title ?? "Bao_cao";
                foreach (char c in Path.GetInvalidFileNameChars())
                    safeTitle = safeTitle.Replace(c, '-');
                string[] invalidChars = { "\\", "/", "*", "?", "\"", "<", ">", "|" };
                foreach (var ic in invalidChars)
                    safeTitle = safeTitle.Replace(ic, "-");

                string destFile = Path.Combine(taskPath, $"Mau_01_TTD_{safeTitle}.docx");

                task.FinalReport.TryGetValue("start_date", out string start);
                start ??= "";
                task.FinalReport.TryGetValue("first_sent_date", out string first);
                first ??= "";
                task.FinalReport.TryGetValue("completion_date", out string comp);
                comp ??= "";
                task.FinalReport.TryGetValue("final_report_date", out string report);
                report ??= "";

                string diff12 = GetDaysBetween(start, first);
                string diff34 = GetDaysBetween(comp, report);

                var value = new Dictionary<string, object>
                {
                    { "title", task.Title ?? "" },
                    { "startDate", start },
                    { "firstSentDate", first },
                    { "completionDate", comp },
                    { "finalReportDate", report },
                    { "diff12", diff12 },
                    { "diff34", diff34 }
                };

                await Task.Run(() => MiniWord.SaveAsByTemplate(destFile, templatePath, value));

                return (true, "Xuất thành công", destFile);
            }
            catch (Exception ex)
            {
                return (false, $"Ngoại lệ xảy ra: {ex.Message}", "");
            }
        }

        private static DateTime? ParseDate(string? dateStr)
        {
            if (string.IsNullOrWhiteSpace(dateStr) || dateStr == "N/A") return null;
            string raw = dateStr.Trim();
            if (raw.Length > 10) raw = raw.Substring(0, 10);
            string[] formats = { "dd/MM/yyyy", "yyyy-MM-dd" };
            if (DateTime.TryParseExact(raw, formats, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dt))
                return dt;
            return null;
        }

        private static string GetDaysBetween(string d1, string d2)
        {
            var date1 = ParseDate(d1);
            var date2 = ParseDate(d2);
            if (date1 != null && date2 != null)
                return Math.Abs((date2.Value - date1.Value).Days).ToString();
            return "...";
        }
    }
}
