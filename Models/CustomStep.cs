using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using Microsoft.UI.Xaml;

namespace TaskApp_WinUI3.Models
{
    /// <summary>
    /// Một bước xử lý (step) trong một vòng thẩm định (round).
    /// </summary>
    public class CustomStep
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];

        [JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        [JsonPropertyName("note")]
        public string Note { get; set; } = string.Empty;

        [JsonPropertyName("is_done")]
        public bool IsDone { get; set; } = false;

        [JsonPropertyName("insights")]
        public List<TaskInsight> Insights { get; set; } = [];

        [JsonPropertyName("created_at")]
        public string CreatedAt { get; set; } = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");

        // ── Display helpers ─────────────────────────────────────────────────
        [JsonIgnore]
        public string StatusIcon => IsDone ? "✅" : "⬜";

        [JsonIgnore]
        public int InsightCount => Insights?.Count ?? 0;

        [JsonIgnore]
        public string InsightSummary => InsightCount == 0
            ? "Chưa có nhận xét"
            : $"{InsightCount} nhận xét";
        [JsonIgnore]
        public Visibility NoteVisibility
        {
            get
            {
                return !string.IsNullOrEmpty(Note)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        }

        [JsonIgnore]
        public Visibility InsightsVisibility
        {
            get
            {
                return Insights != null && Insights.Count > 0
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        }

    }
}
