using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace TaskApp_WinUI3.Models
{
    /// <summary>
    /// Một vòng thẩm định (round) — nhóm nhiều bước xử lý (CustomStep).
    /// </summary>
    public class TaskRound
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("steps")]
        public List<CustomStep> Steps { get; set; } = [];

        [JsonPropertyName("created_at")]
        public string CreatedAt { get; set; } = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
        [JsonPropertyName("sent_date")]
        public string SentDate { get; set; } = "";

        [JsonPropertyName("received_date")]
        public string ReceivedDate { get; set; } = "";
        [JsonPropertyName("is_completed")]
        public bool IsCompleted { get; set; } = false;

        // ── Display helpers ─────────────────────────────────────────────────
        [JsonIgnore]
        public int StepCount => Steps?.Count ?? 0;

        [JsonIgnore]
        public int DoneStepCount => Steps?.Count(s => s.IsDone) ?? 0;

        [JsonIgnore]
        public string ProgressText => StepCount == 0
            ? "Chưa có bước"
            : $"{DoneStepCount}/{StepCount} bước";

        [JsonIgnore]
        public double ProgressPercent => StepCount == 0
            ? 0
            : (double)DoneStepCount / StepCount * 100.0;

        [JsonIgnore]
        public string StatusIcon => IsCompleted ? "✅" : (StepCount == 0 ? "⬜" : "🔄");
    }
}
