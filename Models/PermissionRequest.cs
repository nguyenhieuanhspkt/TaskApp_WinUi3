using System;
using System.Text.Json.Serialization;

namespace TaskApp_WinUI3.Models
{
    public class PermissionRequest
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];

        [JsonPropertyName("folder")]
        public string TaskFolder { get; set; } = "";

        [JsonPropertyName("year")]
        public int TaskYear { get; set; }

        [JsonPropertyName("is_private")]
        public bool IsPrivate { get; set; }

        [JsonPropertyName("requester")]
        public string Requester { get; set; } = "";

        [JsonPropertyName("requested_at")]
        public DateTime RequestedAt { get; set; } = DateTime.Now;

        [JsonPropertyName("status")]
        public string Status { get; set; } = "pending";

        [JsonPropertyName("resolved_by")]
        public string? ResolvedBy { get; set; }

        [JsonPropertyName("resolved_at")]
        public DateTime? ResolvedAt { get; set; }

        [JsonIgnore]
        public string StatusDisplay => Status switch
        {
            "pending" => "Đang chờ",
            "approved" => "Đã duyệt",
            "denied" => "Từ chối",
            _ => Status
        };

        [JsonIgnore]
        public string RequestedAtDisplay => RequestedAt.ToString("dd/MM HH:mm");
    }
}
