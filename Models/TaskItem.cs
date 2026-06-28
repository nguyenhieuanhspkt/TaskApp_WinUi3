using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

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
        public bool IsPrivate { get; set; } = true;

        [JsonPropertyName("shared_with")]
        public List<string> SharedWith { get; set; } = [];

        [JsonPropertyName("target_user")]
        public string TargetUser { get; set; } = string.Empty;

        [JsonPropertyName("history")]
        public List<string> History { get; set; } = [];

        [JsonPropertyName("final_report")]
        public Dictionary<string, string> FinalReport { get; set; } = [];

        [JsonIgnore]
        public string CalculatedLocalPath { get; set; } = string.Empty;

        [JsonIgnore]
        public string SharePointItemId { get; set; } = string.Empty;

        [JsonIgnore]
        public Microsoft.UI.Xaml.Visibility PrivateBadgeVisibility =>
            IsPrivate && !string.IsNullOrEmpty(TargetUser) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

        [JsonIgnore]
        public string StatusText => Status switch
        {
            "doing" => "Đang xử lý",
            "sent" => "Đã gửi",
            "done" => "Hoàn thành",
            _ => Status
        };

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
                IsPrivate = Convert.ToBoolean(data.GetValueOrDefault("is_private", true)),
                TargetUser = data.GetValueOrDefault("target_user", "") as string ?? "",
                SharedWith = data.GetValueOrDefault("shared_with", new List<string>()) as List<string> ?? [],
                History = data.GetValueOrDefault("history", new List<string>()) as List<string> ?? [],
                FinalReport = data.GetValueOrDefault("final_report", new Dictionary<string, string>()) as Dictionary<string, string> ?? []
            };
        }
    }
}