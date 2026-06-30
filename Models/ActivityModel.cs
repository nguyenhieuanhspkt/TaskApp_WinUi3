using System;

namespace TaskApp_WinUI3.Models
{
    public class ActivityModel
    {
        public string Id { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public string UserAvatar { get; set; } = string.Empty; // initials like "HH", "TK", "NC", "AH"
        public string ActionDescription { get; set; } = string.Empty;
        public DateTime Timestamp { get; set; }

        public string TimeAgo
        {
            get
            {
                var span = DateTime.Now - Timestamp;
                if (span.TotalDays >= 365) return $"{(int)(span.TotalDays / 365)} năm trước";
                if (span.TotalDays >= 30) return $"{(int)(span.TotalDays / 30)} tháng trước";
                if (span.TotalDays >= 1) return $"{(int)span.TotalDays} ngày trước";
                if (span.TotalHours >= 1) return $"{(int)span.TotalHours} giờ trước";
                if (span.TotalMinutes >= 1) return $"{(int)span.TotalMinutes} phút trước";
                return "Vừa xong";
            }
        }

        public string TimeFormatted => Timestamp.ToString("HH:mm");
    }
}
