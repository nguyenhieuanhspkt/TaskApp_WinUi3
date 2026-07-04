using System.Text.Json.Serialization;

namespace TaskApp_WinUI3.Models
{
    public class NodeInfo
    {
        [JsonPropertyName("node_id")]
        public string NodeId { get; set; } = "";

        [JsonPropertyName("user_name")]
        public string UserName { get; set; } = "";

        [JsonPropertyName("machine_name")]
        public string MachineName { get; set; } = "";

        [JsonPropertyName("ip")]
        public string Ip { get; set; } = "";

        [JsonPropertyName("status")]
        public string Status { get; set; } = "active";

        [JsonPropertyName("last_seen")]
        public string LastSeen { get; set; } = "";

        [JsonPropertyName("lease_expire")]
        public string LeaseExpire { get; set; } = "";

        [JsonPropertyName("can_host")]
        public bool CanHost { get; set; } = true;

        [JsonPropertyName("device_priority")]
        public int DevicePriority { get; set; } = 1;

        [JsonPropertyName("started_at")]
        public string StartedAt { get; set; } = "";

        [JsonPropertyName("updated_at")]
        public string UpdatedAt { get; set; } = "";
    }
}
