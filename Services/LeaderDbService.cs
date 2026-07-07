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
        public const int LeaseSeconds = 5700; // 95 minutes

        private readonly IDatabaseService _db;

        // Constructor bây giờ cực kỳ an toàn, chỉ nhận Dependency Injection
        public LeaderDbService(IDatabaseService databaseService)
        {
            _db = databaseService;
        }

        public async Task<bool> TestConnectionAsync()
        {
            // Ủy quyền việc test kết nối cho DatabaseService (đã có cơ chế retry)
            return await _db.TestConnectionAsync();
        }

        public async Task HeartbeatAsync(NodeInfo node)
        {
            // Kiểm tra an toàn: Nếu chưa đọc được .env, bỏ qua, không làm sập app
            if (!_db.IsInitialized)
            {
                Debug.WriteLine("[LeaderDb] Heartbeat skipped: Database chưa khởi tạo.");
                return;
            }

            try
            {
                // Mở kết nối trực tiếp từ _db.DataSource
                await using var conn = await _db.DataSource.OpenConnectionAsync();

                const string sql = @"
                    INSERT INTO leader_nodes (node_id, user_name, machine_name, ip, status, can_host, device_priority, last_seen, lease_expire, started_at, updated_at)
                    VALUES (@node_id, @user_name, @machine_name, @ip, 'active', TRUE, 1, NOW(), NOW() + INTERVAL '5700 seconds', @started_at, NOW())
                    ON CONFLICT (node_id) DO UPDATE SET
                        ip = @ip,
                        status = 'active',
                        last_seen = NOW(),
                        lease_expire = NOW() + INTERVAL '5700 seconds',
                        updated_at = NOW()";

                await using var cmd = new NpgsqlCommand(sql, conn);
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

            // Kiểm tra an toàn
            if (!_db.IsInitialized)
            {
                Debug.WriteLine("[LeaderDb] GetAliveNodes skipped: Database chưa khởi tạo.");
                return result;
            }

            try
            {
                await using var conn = await _db.DataSource.OpenConnectionAsync();

                const string sql = @"
                    SELECT node_id, user_name, machine_name, ip, status, can_host, device_priority,
                           last_seen, lease_expire, started_at, updated_at
                    FROM leader_nodes
                    WHERE status = 'active' AND lease_expire > NOW()";

                await using var cmd = new NpgsqlCommand(sql, conn);
                await using var reader = await cmd.ExecuteReaderAsync();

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

        public async Task RenewLeaseAsync(string nodeId)
        {
            // Kiểm tra an toàn
            if (!_db.IsInitialized) return;

            try
            {
                await using var conn = await _db.DataSource.OpenConnectionAsync();
                const string sql = @"
                    UPDATE leader_nodes
                    SET last_seen = NOW(),
                        lease_expire = NOW() + INTERVAL '5700 seconds',
                        updated_at = NOW()
                    WHERE node_id = @node_id AND status = 'active'";
                await using var cmd = new NpgsqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("node_id", nodeId);
                await cmd.ExecuteNonQueryAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LeaderDb] RenewLease FAIL: {ex.Message}");
            }
        }

        public async Task MarkShutdownAsync(string nodeId)
        {
            // Kiểm tra an toàn
            if (!_db.IsInitialized) return;

            try
            {
                await using var conn = await _db.DataSource.OpenConnectionAsync();

                const string sql = @"
                    UPDATE leader_nodes
                    SET status = 'shutdown', lease_expire = NOW(), updated_at = NOW()
                    WHERE node_id = @node_id";

                await using var cmd = new NpgsqlCommand(sql, conn);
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