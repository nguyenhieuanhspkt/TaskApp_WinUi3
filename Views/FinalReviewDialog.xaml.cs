using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class FinalReviewDialog : ContentDialog
    {
        private readonly TaskItem _task;
        private readonly DateTime _defaultFallbackDate;

        public Dictionary<string, string> Result
        {
            get
            {
                return new Dictionary<string, string>
                {
                    ["start_date"] = FormatDate(StartDatePicker.Date),
                    ["first_sent_date"] = FormatDate(FirstSentDatePicker.Date),
                    ["sent_count"] = SentCountTextBox.Text.Trim(),
                    ["completion_date"] = FormatDate(CompletionDatePicker.Date),
                    ["final_report_date"] = FormatDate(FinalReportDatePicker.Date)
                };
            }
        }

        public FinalReviewDialog(TaskItem task)
        {
            InitializeComponent();
            _task = task;

            Title = $"Rà soát lập bảng thống kê tiến độ thẩm định - tên: {task.Title}";
            TaskInfoText.Text = $"Hồ sơ: {task.Folder ?? "N/A"}";

            // Lấy ngày gốc của Task để làm mốc fallback
            var startDt = ParseStoredDate(task.StartDate);
            _defaultFallbackDate = startDt ?? DateTime.Today;

            LoadData();
            
            // Validate form khi thay đổi số lần chỉnh sửa
            SentCountTextBox.TextChanged += (s, e) => ValidateForm();
            ValidateForm();
        }

        private void LoadData()
        {
            // Bóc tách lịch sử (dành cho lần rà soát đầu tiên)
            var (firstH, lastH, autoCount) = ParseHistory(_task.History, _task.Year);

            // Dữ liệu đã rà soát cũ (nếu có)
            var oldReport = _task.FinalReport ?? new Dictionary<string, string>();

            // 1. Ngày đề nghị (Mốc cố định)
            oldReport.TryGetValue("start_date", out string? savedStart);
            var startVal = ParseStoredDate(savedStart) ?? ParseStoredDate(_task.StartDate) ?? DateTime.Today;
            StartDatePicker.Date = new DateTimeOffset(startVal);

            // 2. Ngày gửi yêu cầu bổ sung
            oldReport.TryGetValue("first_sent_date", out string? savedFirstSent);
            var firstSentVal = ParseStoredDate(savedFirstSent) ?? firstH ?? _defaultFallbackDate;
            FirstSentDatePicker.Date = new DateTimeOffset(firstSentVal);

            // 3. Ngày đầy đủ nội dung yêu cầu làm rõ
            oldReport.TryGetValue("completion_date", out string? savedCompletion);
            var completionVal = ParseStoredDate(savedCompletion) ?? lastH ?? _defaultFallbackDate;
            CompletionDatePicker.Date = new DateTimeOffset(completionVal);

            // 4. Ngày phát hành báo cáo thẩm định
            oldReport.TryGetValue("final_report_date", out string? savedFinalReport);
            var finalReportVal = ParseStoredDate(savedFinalReport) ?? _defaultFallbackDate;
            FinalReportDatePicker.Date = new DateTimeOffset(finalReportVal);

            // 5. Số lần chỉnh sửa
            oldReport.TryGetValue("sent_count", out string? savedCount);
            if (savedCount != null)
            {
                SentCountTextBox.Text = savedCount;
            }
            else
            {
                SentCountTextBox.Text = autoCount.ToString();
            }
        }

        private void ValidateForm()
        {
            bool isCountOk = !string.IsNullOrWhiteSpace(SentCountTextBox.Text) && 
                             int.TryParse(SentCountTextBox.Text.Trim(), out _);
            IsPrimaryButtonEnabled = isCountOk;
        }

        private string FormatDate(DateTimeOffset dto)
        {
            return dto.DateTime.ToString("dd/MM/yyyy");
        }

        private DateTime? ParseStoredDate(string? dateStr)
        {
            if (string.IsNullOrWhiteSpace(dateStr) || dateStr == "N/A")
                return null;

            string raw = dateStr.Trim();
            if (raw.Length > 10)
                raw = raw.Substring(0, 10);

            string[] formats = { "dd/MM/yyyy", "yyyy-MM-dd" };
            if (DateTime.TryParseExact(raw, formats, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dt))
            {
                return dt;
            }
            return null;
        }

        private (DateTime? FirstSent, DateTime? LastSent, int Count) ParseHistory(List<string> history, int taskYear)
        {
            DateTime? firstSent = null;
            DateTime? lastSent = null;
            int count = 0;

            if (history == null) return (null, null, 0);

            foreach (var h in history)
            {
                if (h.Contains("[NGHIEP_VU] Gửi ý kiến"))
                {
                    count++;
                    var date = ParseHistoryDate(h, taskYear);
                    if (date != null)
                    {
                        if (firstSent == null) firstSent = date;
                        lastSent = date;
                    }
                }
            }

            return (firstSent, lastSent, count);
        }

        private DateTime? ParseHistoryDate(string historyEntry, int taskYear)
        {
            try
            {
                int colonIdx = historyEntry.IndexOf(": [");
                if (colonIdx < 0)
                {
                    colonIdx = historyEntry.IndexOf(":");
                }
                if (colonIdx < 0) return null;

                string timePart = historyEntry.Substring(0, colonIdx).Trim(); // "dd/MM HH:mm" hoặc "dd/MM/yyyy HH:mm"
                
                int spaceIdx = timePart.IndexOf(' ');
                if (spaceIdx < 0) spaceIdx = timePart.Length;
                
                string dateStr = timePart.Substring(0, spaceIdx).Trim(); // "dd/MM" hoặc "dd/MM/yyyy"
                string[] dm = dateStr.Split('/');
                if (dm.Length == 2)
                {
                    if (int.TryParse(dm[0], out int d) && int.TryParse(dm[1], out int m))
                    {
                        return new DateTime(taskYear, m, d);
                    }
                }
                else if (dm.Length == 3)
                {
                    if (int.TryParse(dm[0], out int d) && int.TryParse(dm[1], out int m) && int.TryParse(dm[2], out int y))
                    {
                        return new DateTime(y, m, d);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ParseHistoryDate] Lỗi: {ex.Message}");
            }
            return null;
        }
    }
}
