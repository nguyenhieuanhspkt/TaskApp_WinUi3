using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace TaskApp_WinUI3.Models
{
    public class TaskItem
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("year")]
        public int Year { get; set; }

        [JsonPropertyName("folder")]
        public string Folder { get; set; } = string.Empty;

        [JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        [JsonPropertyName("group_id")]
        public string GroupId { get; set; } = string.Empty;

        [JsonPropertyName("category")]
        public string Category { get; set; } = string.Empty;

        [JsonPropertyName("status")]
        public string Status { get; set; } = string.Empty;

        [JsonPropertyName("author")]
        public string Author { get; set; } = string.Empty;

        [JsonPropertyName("start_date")]
        public string StartDate { get; set; } = string.Empty;

        [JsonPropertyName("due_date")]
        public string DueDate { get; set; } = string.Empty;

        [JsonPropertyName("deadline")]
        public string Deadline { get; set; } = string.Empty;

        [JsonPropertyName("pending_reason")]
        public string PendingReason { get; set; } = string.Empty;

        [JsonPropertyName("content")]
        public string Content { get; set; } = string.Empty;

        [JsonPropertyName("created_at")]
        public string CreatedAt { get; set; } = string.Empty;

        [JsonPropertyName("edited_at")]
        public string EditedAt { get; set; } = string.Empty;

        [JsonPropertyName("is_private")]
        public bool IsPrivate { get; set; } = false;

        [JsonPropertyName("shared_with")]
        public List<string> SharedWith { get; set; } = [];

        [JsonPropertyName("target_user")]
        public string TargetUser { get; set; } = string.Empty;

        [JsonIgnore]
        public bool IsActuallyPrivate => IsPrivate && !string.IsNullOrEmpty(TargetUser);

        [JsonIgnore]
        public string StartDateDisplay => NormalizeDateFormat(StartDate);
        [JsonIgnore]
        public string DueDateDisplay => NormalizeDateFormat(DueDate);
        [JsonIgnore]
        public string DeadlineDisplay => NormalizeDateFormat(Deadline);

        public static string NormalizeDateFormat(string date)
        {
            if (string.IsNullOrEmpty(date)) return date;
            if (DateTime.TryParseExact(date, "dd/MM/yyyy", null, DateTimeStyles.None, out var dt))
                return date;
            if (DateTime.TryParseExact(date, "yyyy-MM-dd", null, DateTimeStyles.None, out dt))
                return dt.ToString("dd/MM/yyyy");
            if (DateTime.TryParseExact(date, "dd/MM/yyyy HH:mm", null, DateTimeStyles.None, out dt))
                return date;
            if (DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                return dt.ToString("dd/MM/yyyy");
            return date;
        }

        [JsonPropertyName("history")]
        public List<string> History { get; set; } = [];

        [JsonPropertyName("final_report")]
        public Dictionary<string, string> FinalReport { get; set; } = [];

        [JsonIgnore]
        public string CalculatedLocalPath { get; set; } = string.Empty;

        [JsonIgnore]
        public bool CanUserModify { get; set; } = true;

        [JsonIgnore]
        public string SharePointItemId { get; set; } = string.Empty;

        [JsonIgnore]
        public Microsoft.UI.Xaml.Visibility PrivateBadgeVisibility =>
            IsPrivate && !string.IsNullOrEmpty(TargetUser) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

        [JsonIgnore]
        public string PrivateBadgeLabel =>
            IsPrivate && !string.IsNullOrEmpty(TargetUser)
                ? $"🔒 Mật ({TargetUser})"
                : string.Empty;

        [JsonIgnore]
        public bool IsOverdue
        {
            get
            {
                if (Status == "done" || string.IsNullOrEmpty(Deadline)) return false;
                string normalized = NormalizeDateFormat(Deadline);
                if (DateTime.TryParseExact(normalized, "dd/MM/yyyy", null, DateTimeStyles.None, out var d))
                    return d.Date < DateTime.Today;
                return false;
            }
        }

        [JsonIgnore]
        public string StatusText => (Status, IsOverdue) switch
        {
            ("doing", true) => "Quá hạn",
            ("doing", _)    => "Đang xử lý",
            ("sent", _)     => "Đã gửi",
            ("done", _)     => "Hoàn thành",
            _               => Status
        };

        [JsonIgnore]
        public string CategoryText => Category switch
        {
            "dau_thau" => "Đấu thầu",
            "du_toan" => "Dự toán",
            "tham_tra" => "Thẩm tra",
            _ => "Khác"
        };

        [JsonIgnore]
        public SolidColorBrush StatusBgBrush => (Status, IsOverdue) switch
        {
            ("doing", true) => new SolidColorBrush(Color.FromArgb(255, 254, 242, 242)),
            ("doing", _)    => new SolidColorBrush(Color.FromArgb(255, 255, 247, 237)),
            ("sent", _)     => new SolidColorBrush(Color.FromArgb(255, 239, 246, 255)),
            ("done", _)     => new SolidColorBrush(Color.FromArgb(255, 236, 253, 243)),
            _               => new SolidColorBrush(Color.FromArgb(255, 243, 244, 246))
        };

        [JsonIgnore]
        public SolidColorBrush StatusFgBrush => (Status, IsOverdue) switch
        {
            ("doing", true) => new SolidColorBrush(Color.FromArgb(255, 220, 38, 38)),
            ("doing", _)    => new SolidColorBrush(Color.FromArgb(255, 249, 115, 22)),
            ("sent", _)     => new SolidColorBrush(Color.FromArgb(255, 37, 99, 235)),
            ("done", _)     => new SolidColorBrush(Color.FromArgb(255, 22, 163, 74)),
            _               => new SolidColorBrush(Color.FromArgb(255, 102, 102, 102))
        };

        [JsonIgnore]
        public SolidColorBrush DeadlineIconBrush => IsOverdue
            ? new SolidColorBrush(Color.FromArgb(255, 220, 38, 38))
            : new SolidColorBrush(Color.FromArgb(255, 136, 136, 136));

        [JsonIgnore]
        public SolidColorBrush StatusCircleBrush => StatusFgBrush;

        [JsonIgnore]
        public Microsoft.UI.Xaml.Visibility SentButtonVisibility =>
            (Status == "doing" && CanUserModify) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

        [JsonIgnore]
        public Microsoft.UI.Xaml.Visibility DoneButtonVisibility =>
            (Status == "doing" && CanUserModify) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

        [JsonIgnore]
        public Microsoft.UI.Xaml.Visibility SentCompleteButtonVisibility =>
            (Status == "sent" && CanUserModify) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

        [JsonIgnore]
        public Microsoft.UI.Xaml.Visibility ReceiveBackButtonVisibility =>
            (Status == "sent" && CanUserModify) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

        [JsonIgnore]
        public SolidColorBrush CategoryBgBrush => Category switch
        {
            "dau_thau" => new SolidColorBrush(Color.FromArgb(255, 254, 215, 170)),
            "du_toan"  => new SolidColorBrush(Color.FromArgb(255, 219, 234, 254)),
            "tham_tra" => new SolidColorBrush(Color.FromArgb(255, 204, 251, 241)),
            _          => new SolidColorBrush(Color.FromArgb(255, 243, 244, 246))
        };

        [JsonIgnore]
        public SolidColorBrush CategoryFgBrush => Category switch
        {
            "dau_thau" => new SolidColorBrush(Color.FromArgb(255, 194, 65, 12)),
            "du_toan"  => new SolidColorBrush(Color.FromArgb(255, 29, 78, 216)),
            "tham_tra" => new SolidColorBrush(Color.FromArgb(255, 15, 118, 110)),
            _          => new SolidColorBrush(Color.FromArgb(255, 107, 114, 128))
        };

        private static readonly Dictionary<string, SolidColorBrush> UserColorBrushes = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Hoangbh"] = new SolidColorBrush(Color.FromArgb(255, 37, 99, 235)),
            ["Kietnht"] = new SolidColorBrush(Color.FromArgb(255, 217, 119, 6)),
            ["Chinvn"]  = new SolidColorBrush(Color.FromArgb(255, 5, 150, 105)),
            ["hieuna_3"] = new SolidColorBrush(Color.FromArgb(255, 124, 58, 237)),
            ["tuank"]   = new SolidColorBrush(Color.FromArgb(255, 220, 38, 38)),
            ["vt4"]     = new SolidColorBrush(Color.FromArgb(255, 8, 145, 178)),
        };

        [JsonIgnore]
        public SolidColorBrush AuthorColorBrush =>
            !string.IsNullOrEmpty(Author) && UserColorBrushes.TryGetValue(Author, out var brush)
                ? brush
                : new SolidColorBrush(Color.FromArgb(255, 102, 102, 102));

        public static TaskItem FromDict(Dictionary<string, object> data)
        {
            return new TaskItem
            {
                Id = Convert.ToInt32(data.GetValueOrDefault("id", 0)),
                Year = Convert.ToInt32(data.GetValueOrDefault("year", DateTime.Now.Year)),
                Folder = data.GetValueOrDefault("folder", "") as string ?? "",
                Title = data.GetValueOrDefault("title", "") as string ?? "",
                GroupId = data.GetValueOrDefault("group_id", "") as string ?? "",
                Category = data.GetValueOrDefault("category", "du_toan") as string ?? "",
                Status = data.GetValueOrDefault("status", "doing") as string ?? "",
                Author = data.GetValueOrDefault("author", "") as string ?? "",
                StartDate = data.GetValueOrDefault("start_date", "") as string ?? "",
                DueDate = data.GetValueOrDefault("due_date", "") as string ?? "",
                Deadline = data.GetValueOrDefault("deadline", "") as string ?? "",
                PendingReason = data.GetValueOrDefault("pending_reason", "") as string ?? "",
                Content = data.GetValueOrDefault("content", "") as string ?? "",
                CreatedAt = data.GetValueOrDefault("created_at", "") as string ?? "",
                EditedAt = data.GetValueOrDefault("edited_at", "") as string ?? "",
                IsPrivate = Convert.ToBoolean(data.GetValueOrDefault("is_private", false))
                    && !string.IsNullOrEmpty(data.GetValueOrDefault("target_user", "") as string ?? ""),
                TargetUser = data.GetValueOrDefault("target_user", "") as string ?? "",
                SharedWith = data.GetValueOrDefault("shared_with", new List<string>()) as List<string> ?? [],
                History = data.GetValueOrDefault("history", new List<string>()) as List<string> ?? [],
                FinalReport = data.GetValueOrDefault("final_report", new Dictionary<string, string>()) as Dictionary<string, string> ?? []
            };
        }
    }
}