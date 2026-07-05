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
        private bool _insightDirty;

        public Dictionary<string, string> Result
        {
            get
            {
                return new Dictionary<string, string>
                {
                    ["start_date"] = FormatDate(StartDatePicker.Date),
                    ["first_sent_date"] = FormatDate(FirstSentDatePicker.Date),
                    ["completion_date"] = FormatDate(CompletionDatePicker.Date),
                    ["sent_count"] = SentCountTextBox.Text.Trim(),
                    ["final_report_date"] = FormatDate(FinalReportDatePicker.Date),
                    ["insight_json"] = BuildInsightJson()
                };
            }
        }

        public FinalReviewDialog(TaskItem task)
        {
            InitializeComponent();
            _task = task;

            TaskInfoText.Text = $"{task.Title} · {task.Folder ?? "N/A"}";

            LoadData();
            BindEvents();
            ValidateForm();
        }

        private void LoadData()
        {
            var (firstH, lastH, autoCount) = ParseHistory(_task.History, _task.Year);
            var oldReport = _task.FinalReport ?? new Dictionary<string, string>();

            // 1. Ngày đề nghị
            oldReport.TryGetValue("start_date", out string? savedStart);
            var startVal = ParseStoredDate(savedStart) ?? ParseStoredDate(_task.StartDate) ?? DateTime.Today;
            SetDateWithConfidence(StartDatePicker, startVal, savedStart == null && _task.StartDate != null);

            // 2. Ngày gửi yêu cầu bổ sung
            oldReport.TryGetValue("first_sent_date", out string? savedFirstSent);
            var firstSentVal = ParseStoredDate(savedFirstSent) ?? firstH ?? DateTime.Today;
            SetDateWithConfidence(FirstSentDatePicker, firstSentVal, savedFirstSent == null && firstH != null);

            // 3. Ngày đầy đủ nội dung yêu cầu làm rõ
            oldReport.TryGetValue("completion_date", out string? savedCompletion);
            var completionVal = ParseStoredDate(savedCompletion) ?? lastH ?? DateTime.Today;
            SetDateWithConfidence(CompletionDatePicker, completionVal, savedCompletion == null && lastH != null);

            // 4. Ngày hoàn tất
            oldReport.TryGetValue("final_report_date", out string? savedFinalReport);
            var finalReportVal = ParseStoredDate(savedFinalReport) ?? DateTime.Today;
            SetDateWithConfidence(FinalReportDatePicker, finalReportVal, savedFinalReport == null);

            // 5. Số lần phản hồi
            oldReport.TryGetValue("sent_count", out string? savedCount);
            SentCountTextBox.Text = savedCount ?? autoCount.ToString();

            ScheduleInsightUpdate();
        }

        private void SetDateWithConfidence(CalendarDatePicker picker, DateTime date, bool fromHistory)
        {
            picker.Date = new DateTimeOffset(date);
        }

        private void BindEvents()
        {
            void OnFieldChanged(object? sender, object? e)
            {
                ValidateForm();
                ScheduleInsightUpdate();
            }

            StartDatePicker.DateChanged += OnFieldChanged;
            FirstSentDatePicker.DateChanged += OnFieldChanged;
            CompletionDatePicker.DateChanged += OnFieldChanged;
            FinalReportDatePicker.DateChanged += OnFieldChanged;

            SentCountTextBox.TextChanged += (s, e) =>
            {
                ValidateForm();
                ScheduleInsightUpdate();
            };
        }

        private void ScheduleInsightUpdate()
        {
            if (_insightDirty) return;
            _insightDirty = true;
            _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                _insightDirty = false;
                UpdateInsight();
            });
        }

        private void UpdateInsight()
        {
            var start = StartDatePicker.Date?.DateTime ?? DateTime.MinValue;
            var firstSent = FirstSentDatePicker.Date?.DateTime ?? DateTime.MinValue;
            var completion = CompletionDatePicker.Date?.DateTime ?? DateTime.MinValue;
            var final = FinalReportDatePicker.Date?.DateTime ?? DateTime.MinValue;
            var countText = SentCountTextBox.Text.Trim();

            int.TryParse(countText, out int sentCount);

            bool hasStart = start != DateTime.MinValue;
            bool hasFirstSent = firstSent != DateTime.MinValue;
            bool hasCompletion = completion != DateTime.MinValue;
            bool hasFinal = final != DateTime.MinValue;

            string duration = "";
            string diff12 = "";
            string loopInfo = "";
            string diff34 = "";
            List<string> warnings = new();

            if (hasStart && hasFinal)
            {
                int days = (int)(final.Date - start.Date).TotalDays;
                duration = days >= 0 ? $"⏱ Thời gian xử lý: {days} ngày" : "";
                if (days < 0)
                    warnings.Add("Ngày hoàn tất sớm hơn ngày đề nghị.");
            }

            if (hasStart && hasFirstSent)
            {
                int d12 = (int)(firstSent.Date - start.Date).TotalDays;
                diff12 = d12 >= 0
                    ? $"📅 Ngày 1→2: {d12} ngày"
                    : "📅 Ngày 1→2: ...";
                if (d12 < 0)
                    warnings.Add("Ngày gửi bổ sung sớm hơn ngày đề nghị.");
            }

            if (sentCount > 0 || hasFirstSent)
            {
                loopInfo = $"🔄 Số vòng phản hồi: {Math.Max(sentCount, hasFirstSent ? 1 : 0)}";
            }

            if (hasCompletion && hasFinal)
            {
                int d34 = (int)(final.Date - completion.Date).TotalDays;
                diff34 = d34 >= 0
                    ? $"📅 Ngày 3→4: {d34} ngày"
                    : "📅 Ngày 3→4: ...";
                if (d34 < 0)
                    warnings.Add("Ngày phát hành báo cáo sớm hơn ngày đầy đủ nội dung.");
            }

            if (hasCompletion && hasFirstSent && completion < firstSent)
                warnings.Add("Ngày đầy đủ nội dung sớm hơn ngày gửi bổ sung.");

            DurationText.Text = duration;
            Diff12Text.Text = diff12;
            LoopCountText.Text = loopInfo;
            Diff34Text.Text = diff34;
            WarningText.Text = warnings.Count > 0 ? "⚠ " + string.Join("\n⚠ ", warnings) : "";

            InsightPanel.Visibility = (hasStart || hasCompletion || hasFinal || sentCount > 0)
                ? Microsoft.UI.Xaml.Visibility.Visible
                : Microsoft.UI.Xaml.Visibility.Collapsed;
        }

        private string BuildInsightJson()
        {
            var start = StartDatePicker.Date?.DateTime ?? DateTime.MinValue;
            var firstSent = FirstSentDatePicker.Date?.DateTime ?? DateTime.MinValue;
            var completion = CompletionDatePicker.Date?.DateTime ?? DateTime.MinValue;
            var final = FinalReportDatePicker.Date?.DateTime ?? DateTime.MinValue;
            int.TryParse(SentCountTextBox.Text.Trim(), out int sentCount);

            int ComputeDays(DateTime a, DateTime b)
            {
                if (a == DateTime.MinValue || b == DateTime.MinValue) return -1;
                return (int)(b.Date - a.Date).TotalDays;
            }

            int d12 = ComputeDays(start, firstSent);
            int d34 = ComputeDays(completion, final);
            int duration = ComputeDays(start, final);

            return System.Text.Json.JsonSerializer.Serialize(new
            {
                duration_days = duration >= 0 ? (int?)duration : null,
                diff_1_2 = d12 >= 0 ? (int?)d12 : null,
                diff_3_4 = d34 >= 0 ? (int?)d34 : null,
                loop_count = sentCount,
                auto_filled = false,
                warned = !string.IsNullOrEmpty(WarningText.Text)
            });
        }

        private void ValidateForm()
        {
            bool isCountOk = !string.IsNullOrWhiteSpace(SentCountTextBox.Text) &&
                             int.TryParse(SentCountTextBox.Text.Trim(), out int count) && count >= 0;
            IsPrimaryButtonEnabled = isCountOk;
        }

        private string FormatDate(DateTimeOffset? dto)
        {
            return dto?.DateTime.ToString("dd/MM/yyyy") ?? DateTime.Today.ToString("dd/MM/yyyy");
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
                return dt;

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

                string timePart = historyEntry.Substring(0, colonIdx).Trim();

                int spaceIdx = timePart.IndexOf(' ');
                if (spaceIdx < 0) spaceIdx = timePart.Length;

                string dateStr = timePart.Substring(0, spaceIdx).Trim();
                string[] dm = dateStr.Split('/');
                if (dm.Length == 2)
                {
                    if (int.TryParse(dm[0], out int d) && int.TryParse(dm[1], out int m))
                        return new DateTime(taskYear, m, d);
                }
                else if (dm.Length == 3)
                {
                    if (int.TryParse(dm[0], out int d) && int.TryParse(dm[1], out int m) && int.TryParse(dm[2], out int y))
                        return new DateTime(y, m, d);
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
