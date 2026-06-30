using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace TaskApp_WinUI3.Models
{
    public class LeaderRegistry
    {
        [JsonPropertyName("current_host")]
        public string CurrentHost { get; set; } = string.Empty;

        [JsonPropertyName("current_host_ip")]
        public string CurrentHostIp { get; set; } = string.Empty;

        [JsonPropertyName("status")]
        public string Status { get; set; } = "active";

        [JsonPropertyName("next_host")]
        public string NextHost { get; set; } = string.Empty;

        [JsonPropertyName("next_host_ip")]
        public string NextHostIp { get; set; } = string.Empty;

        [JsonPropertyName("started_at")]
        public string StartedAt { get; set; } = string.Empty;

        [JsonPropertyName("updated_at")]
        public string UpdatedAt { get; set; } = string.Empty;

        [JsonPropertyName("active_clients")]
        public Dictionary<string, ClientInfo> ActiveClients { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public class ClientInfo
    {
        [JsonPropertyName("ip")]
        public string Ip { get; set; } = string.Empty;

        [JsonPropertyName("last_seen")]
        public string LastSeen { get; set; } = string.Empty;
    }
}
