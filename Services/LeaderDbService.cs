using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Npgsql;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public class LeaderDbService
    {
        private readonly string _connectionString;

        public LeaderDbService(string connectionString)
        {
            _connectionString = NormalizeConnectionString(connectionString);
        }

        private static string NormalizeConnectionString(string raw)
        {
            if (!raw.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase) &&
                !raw.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase))
                return raw;

            try
            {
                var uri = new Uri(raw);
                string userInfo = uri.UserInfo;
                string user = "", pass = "";
                int colonIdx = userInfo.IndexOf(':');
                if (colonIdx >= 0)
                {
                    user = userInfo[..colonIdx];
                    pass = userInfo[(colonIdx + 1)..];
                }
                else
                {
                    user = userInfo;
                }

                string kv = $"Host={uri.Host};Database={uri.AbsolutePath.TrimStart('/')};Username={user};Password={pass}";
                if (uri.Port > 0) kv += $";Port={uri.Port}";

                string query = uri.Query.TrimStart('?');
                if (!string.IsNullOrEmpty(query))
                {
                    foreach (string part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
                    {
                        string[] p = part.Split('=', 2);
                        if (p.Length == 2 && !p[0].Equals("channel_binding", StringComparison.OrdinalIgnoreCase))
                            kv += $";{p[0]}={p[1]}";
                    }
                }

                return kv;
            }
            catch
            {
                return raw;
            }
        }

        public async Task<bool> TestConnectionAsync()
        {
            try
            {
                using var conn = new NpgsqlConnection(_connectionString);
                await conn.OpenAsync();
                using var cmd = new NpgsqlCommand("SELECT 1", conn);
                await cmd.ExecuteScalarAsync();
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LeaderDb] TestConnection FAIL: {ex.Message}");
                return false;
            }
        }

        public async Task HeartbeatAsync(NodeInfo node)
        {
            try
            {
                using var conn = new NpgsqlConnection(_connectionString);
                await conn.OpenAsync();

                const string sql = @"
                    INSERT INTO leader_nodes (node_id, user_name, machine_name, ip, status, can_host, device_priority, last_seen, lease_expire, started_at, updated_at)
                    VALUES (@node_id, @user_name, @machine_name, @ip, 'active', TRUE, 1, NOW(), NOW() + INTERVAL '10 seconds', @started_at, NOW())
                    ON CONFLICT (node_id) DO UPDATE SET
                        ip = @ip,
                        status = 'active',
                        last_seen = NOW(),
                        lease_expire = NOW() + INTERVAL '10 seconds',
                        updated_at = NOW()";

                using var cmd = new NpgsqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("node_id", node.NodeId);
                cmd.Parameters.AddWithValue("user_name", node.UserName);
                cmd.Parameters.AddWithValue("machine_name", node.MachineName);
                cmd.Parameters.AddWithValue("ip", node.Ip);
                cmd.Parameters.AddWithValue("started_at", DateTime.Parse(node.StartedAt, null, System.Globalization.DateTimeStyles.RoundtripKind));
                await cmd.ExecuteNonQueryAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LeaderDb] Heartbeat FAIL: {ex.Message}");
            }
        }

        public async Task<List<NodeInfo>> GetAliveNodesAsync()
        {
            var result = new List<NodeInfo>();
            try
            {
                using var conn = new NpgsqlConnection(_connectionString);
                await conn.OpenAsync();

                const string sql = @"
                    SELECT node_id, user_name, machine_name, ip, status, can_host, device_priority,
                           last_seen, lease_expire, started_at, updated_at
                    FROM leader_nodes
                    WHERE status = 'active' AND lease_expire > NOW()";

                using var cmd = new NpgsqlCommand(sql, conn);
                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    result.Add(new NodeInfo
                    {
                        NodeId = reader.GetString(reader.GetOrdinal("node_id")),
                        UserName = reader.GetString(reader.GetOrdinal("user_name")),
                        MachineName = reader.GetString(reader.GetOrdinal("machine_name")),
                        Ip = reader.GetString(reader.GetOrdinal("ip")),
                        Status = reader.GetString(reader.GetOrdinal("status")),
                        CanHost = reader.GetBoolean(reader.GetOrdinal("can_host")),
                        DevicePriority = reader.GetInt32(reader.GetOrdinal("device_priority")),
                        LastSeen = reader.GetDateTime(reader.GetOrdinal("last_seen")).ToString("o"),
                        LeaseExpire = reader.GetDateTime(reader.GetOrdinal("lease_expire")).ToString("o"),
                        StartedAt = reader.IsDBNull(reader.GetOrdinal("started_at"))
                            ? ""
                            : reader.GetDateTime(reader.GetOrdinal("started_at")).ToString("o"),
                        UpdatedAt = reader.IsDBNull(reader.GetOrdinal("updated_at"))
                            ? ""
                            : reader.GetDateTime(reader.GetOrdinal("updated_at")).ToString("o"),
                    });
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LeaderDb] GetAliveNodes FAIL: {ex.Message}");
            }
            return result;
        }

        public async Task MarkShutdownAsync(string nodeId)
        {
            try
            {
                using var conn = new NpgsqlConnection(_connectionString);
                await conn.OpenAsync();

                const string sql = @"
                    UPDATE leader_nodes
                    SET status = 'shutdown', lease_expire = NOW(), updated_at = NOW()
                    WHERE node_id = @node_id";

                using var cmd = new NpgsqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("node_id", nodeId);
                await cmd.ExecuteNonQueryAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LeaderDb] MarkShutdown FAIL: {ex.Message}");
            }
        }
    }
}
