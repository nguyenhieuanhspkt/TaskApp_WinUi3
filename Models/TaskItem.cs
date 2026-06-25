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

        // Thay new() bằng [] để sửa lỗi dòng 46
        [JsonPropertyName("history")]
        public List<string> History { get; set; } = [];

        // Thay new() bằng [] để sửa lỗi dòng 49
        [JsonPropertyName("final_report")]
        public Dictionary<string, string> FinalReport { get; set; } = [];

        [JsonIgnore]
        public string CalculatedLocalPath { get; set; } = string.Empty;

        [JsonIgnore]
        public string SharePointItemId { get; set; } = string.Empty;

        [JsonIgnore]
        public string StatusText => Status switch
        {
            "doing" => "Đang xử lý",
            "sent" => "Đã gửi",
            "done" => "Hoàn thành",
            _ => Status
        };
    }
}