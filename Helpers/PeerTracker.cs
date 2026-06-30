using System;
using System.Collections.Generic;
using System.Linq;

namespace TaskApp_WinUI3.Helpers
{
    public class PeerTracker
    {
        private readonly Dictionary<string, ClientInfo> _clients = new(StringComparer.OrdinalIgnoreCase);
        private static readonly TimeSpan ClientTimeout = TimeSpan.FromMinutes(5);

        public void RecordActivity(string username, string ip)
        {
            _clients[username] = new ClientInfo
            {
                Ip = ip,
                LastSeen = DateTime.UtcNow
            };
        }

        public List<(string Username, string Ip)> GetActiveClients(string excludeUsername = "")
        {
            var cutoff = DateTime.UtcNow - ClientTimeout;
            return _clients
                .Where(kvp => kvp.Value.LastSeen >= cutoff)
                .Where(kvp => !string.Equals(kvp.Key, excludeUsername, StringComparison.OrdinalIgnoreCase))
                .Select(kvp => (kvp.Key, kvp.Value.Ip))
                .ToList();
        }

        public string? GetBestSuccessor(string excludeUsername = "")
        {
            var active = GetActiveClients(excludeUsername);
            return active.Count > 0
                ? active.OrderByDescending(x => _clients[x.Username].LastSeen).First().Username
                : null;
        }

        public string? GetClientIp(string username)
        {
            return _clients.TryGetValue(username, out var info) ? info.Ip : null;
        }

        public Dictionary<string, ClientInfo> Snapshot()
        {
            return new Dictionary<string, ClientInfo>(_clients, StringComparer.OrdinalIgnoreCase);
        }

        public class ClientInfo
        {
            public string Ip { get; set; } = string.Empty;
            public DateTime LastSeen { get; set; }
        }
    }
}
