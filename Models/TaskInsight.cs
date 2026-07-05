using System;
using System.Text.Json.Serialization;

namespace TaskApp_WinUI3.Models
{
    /// <summary>
    /// Một ghi chú / nhận xét (insight) trong một bước xử lý hồ sơ.
    /// </summary>
    public class TaskInsight
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];

        [JsonPropertyName("content")]
        public string Content { get; set; } = string.Empty;

        /// <summary>
        /// Điểm đánh giá (0-100). -1 = chưa chấm.
        /// </summary>
        [JsonPropertyName("score")]
        public int Score { get; set; } = -1;

        [JsonPropertyName("rule_key")]
        public string RuleKey { get; set; } = string.Empty;

        [JsonPropertyName("created_at")]
        public string CreatedAt { get; set; } = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");

        // ── Display helpers ─────────────────────────────────────────────────
        [JsonIgnore]
        public string ScoreDisplay => Score < 0 ? "—" : $"{Score}/100";

        [JsonIgnore]
        public bool HasScore => Score >= 0;
    }
}
