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
        public string FolderName { get; set; } = string.Empty;
        public string RelativePath { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;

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

        public string FileIcon
        {
            get
            {
                string desc = (ActionDescription ?? "").ToLower();
                if (desc.Contains(".dwg")) return "ms-appx:///Assets/dwg.png";
                if (desc.Contains(".xlsx") || desc.Contains(".xls")) return "ms-appx:///Assets/excel.png";
                if (desc.Contains(".docx") || desc.Contains(".doc")) return "ms-appx:///Assets/word.png";
                if (desc.Contains(".pdf")) return "ms-appx:///Assets/pdf.png";
                if (desc.Contains(".zip") || desc.Contains(".rar") || desc.Contains(".7z")) return "ms-appx:///Assets/zip.png";
                if (desc.Contains(".png") || desc.Contains(".jpg") || desc.Contains(".jpeg")) return "ms-appx:///Assets/image.png";
                if (desc.Contains("thư mục") || desc.Contains("hồ sơ")) return "ms-appx:///Assets/folder.png";
                return "ms-appx:///Assets/file.png";
            }
        }
    }
}
