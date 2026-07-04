using Microsoft.UI.Xaml;
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace TaskApp_WinUI3.Models
{
    public class EmailAssignment
    {
        [JsonPropertyName("messageId")]
        public string MessageId { get; set; } = "";

        [JsonPropertyName("subject")]
        public string Subject { get; set; } = "";

        [JsonPropertyName("fromName")]
        public string FromName { get; set; } = "";

        [JsonPropertyName("fromEmail")]
        public string FromEmail { get; set; } = "";

        [JsonPropertyName("receivedAt")]
        public DateTime ReceivedAt { get; set; }

        [JsonPropertyName("bodyPreview")]
        public string BodyPreview { get; set; } = "";

        [JsonPropertyName("isNoticed")]
        public bool IsNoticed { get; set; }

        [JsonPropertyName("isTaskCreated")]
        public bool IsTaskCreated { get; set; }

        [JsonPropertyName("isDismissed")]
        public bool IsDismissed { get; set; }

        [JsonPropertyName("hasAttachments")]
        public bool HasAttachments { get; set; }

        [JsonPropertyName("attachmentNames")]
        public List<string> AttachmentNames { get; set; } = new();

        [JsonIgnore]
        public Visibility AttachmentVisibility => HasAttachments ? Visibility.Visible : Visibility.Collapsed;

        [JsonIgnore]
        public string AttachmentDisplay => HasAttachments && AttachmentNames.Count > 0
            ? AttachmentNames[0] + (AttachmentNames.Count > 1 ? $" (+{AttachmentNames.Count - 1} file)" : "")
            : "";

        [JsonPropertyName("taskFolder")]
        public string? TaskFolder { get; set; }

        [JsonIgnore]
        public string TimeAgo
        {
            get
            {
                var span = DateTime.Now - ReceivedAt;
                if (span.TotalMinutes < 1) return "Vừa xong";
                if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes} phút trước";
                if (span.TotalHours < 24) return $"{(int)span.TotalHours} giờ trước";
                return $"{(int)span.TotalDays} ngày trước";
            }
        }

        [JsonIgnore]
        public Visibility CreateButtonVisibility =>
            IsTaskCreated ? Visibility.Collapsed : Visibility.Visible;

        [JsonIgnore]
        public Visibility TaskCreatedBadgeVisibility =>
            IsTaskCreated ? Visibility.Visible : Visibility.Collapsed;

        [JsonIgnore]
        public double CardOpacity => IsTaskCreated ? 0.55 : 1.0;

        [JsonIgnore]
        public string StatusText =>
            IsTaskCreated ? "✅ Đã tạo hồ sơ" : "";
    }
}
