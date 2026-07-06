using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using MongoDB.Driver;
using MongoDB.Bson.Serialization.Attributes;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public class MongoLeaderService : ILeaderElectionDb, IDisposable
    {
        private MongoClient? _client;
        private IMongoCollection<MongoNodeDoc>? _collection;
        private bool _disposed;

        public bool IsConnected { get; private set; }
        public bool IsInitialized => _client != null;
        public string? LastError { get; private set; }
        public event EventHandler<bool>? ConnectionStateChanged;

        private const string DatabaseName = "taskapp";
        private const string CollectionName = "leader_nodes";

        public MongoLeaderService()
        {
            InitializeFromCredentialManager();
        }

        private void InitializeFromCredentialManager()
        {
            string? raw = CredentialHelper.GetMongoConnectionString();
            if (string.IsNullOrEmpty(raw))
            {
                LastError = "Không tìm thấy MongoDB connection string trong Credential Manager.";
                return;
            }

            try
            {
                var settings = MongoClientSettings.FromConnectionString(raw);
                settings.ConnectTimeout = TimeSpan.FromSeconds(5);
                settings.ServerSelectionTimeout = TimeSpan.FromSeconds(5);
                settings.SslSettings = new SslSettings
                {
                    EnabledSslProtocols = System.Security.Authentication.SslProtocols.Tls12,
                    ServerCertificateValidationCallback = (sender, certificate, chain, sslPolicyErrors) => true
                };
                _client = new MongoClient(settings);
                var db = _client.GetDatabase(DatabaseName);
                _collection = db.GetCollection<MongoNodeDoc>(CollectionName);

                EnsureIndexes(db);
                LastError = null;
            }
            catch (Exception ex)
            {
                LastError = $"Lỗi khởi tạo MongoClient: {ex.Message}";
                Debug.WriteLine($"[MongoLeaderService] {LastError}");
            }
        }

        private void EnsureIndexes(IMongoDatabase db)
        {
            try
            {
                var collection = db.GetCollection<MongoNodeDoc>(CollectionName);
                var indexKeys = Builders<MongoNodeDoc>.IndexKeys.Ascending(n => n.NodeId);
                var options = new CreateIndexOptions { Unique = true };
                collection.Indexes.CreateOne(new CreateIndexModel<MongoNodeDoc>(indexKeys, options));

                var compoundKeys = Builders<MongoNodeDoc>.IndexKeys
                    .Ascending(n => n.Status)
                    .Ascending(n => n.LeaseExpire);
                collection.Indexes.CreateOne(new CreateIndexModel<MongoNodeDoc>(compoundKeys));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[MongoLeaderService] EnsureIndexes warning: {ex.Message}");
            }
        }

        public async Task<bool> ReinitializeAsync()
        {
            try
            {
                if (_disposed)
                {
                    LastError = "MongoLeaderService đã được dispose.";
                    return false;
                }

                _client = null;
                _collection = null;
                IsConnected = false;

                InitializeFromCredentialManager();

                if (!IsInitialized)
                    return false;

                return await TestConnectionAsync();
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                Debug.WriteLine($"[MongoLeaderService] Reinitialize FAIL: {ex.Message}");
                return false;
            }
        }

        public async Task<bool> TestConnectionAsync()
        {
            if (!IsInitialized)
            {
                LastError = "MongoDB chưa được khởi tạo. Vui lòng nhập connection string trong Settings.";
                return false;
            }

            try
            {
                await _client!.ListDatabaseNamesAsync();
                IsConnected = true;
                LastError = null;
                ConnectionStateChanged?.Invoke(this, true);
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                Debug.WriteLine($"[MongoLeaderService] TestConnection FAIL: {ex.Message}");
                IsConnected = false;
                ConnectionStateChanged?.Invoke(this, false);
                return false;
            }
        }

        public async Task HeartbeatAsync(NodeInfo node)
        {
            if (!IsInitialized || _collection == null) return;

            try
            {
                var now = DateTime.UtcNow;
                var doc = new MongoNodeDoc
                {
                    NodeId = node.NodeId,
                    UserName = node.UserName,
                    MachineName = node.MachineName,
                    Ip = node.Ip,
                    Status = "active",
                    CanHost = true,
                    DevicePriority = 1,
                    StartedAt = string.IsNullOrEmpty(node.StartedAt)
                        ? now
                        : DateTime.Parse(node.StartedAt, null, System.Globalization.DateTimeStyles.RoundtripKind),
                    LastSeen = now,
                    LeaseExpire = now.AddSeconds(LeaderElectionConstants.LeaseSeconds),
                    UpdatedAt = now
                };

                var filter = Builders<MongoNodeDoc>.Filter.Eq(n => n.NodeId, node.NodeId);
                var options = new ReplaceOptions { IsUpsert = true };
                await _collection.ReplaceOneAsync(filter, doc, options);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[MongoLeaderService] Heartbeat FAIL: {ex.Message}");
            }
        }

        public async Task<List<NodeInfo>> GetAliveNodesAsync()
        {
            var result = new List<NodeInfo>();

            if (!IsInitialized || _collection == null)
                return result;

            try
            {
                var filter = Builders<MongoNodeDoc>.Filter.Eq(n => n.Status, "active")
                    & Builders<MongoNodeDoc>.Filter.Gt(n => n.LeaseExpire, DateTime.UtcNow);

                var docs = await _collection.Find(filter).ToListAsync();

                foreach (var doc in docs)
                {
                    result.Add(new NodeInfo
                    {
                        NodeId = doc.NodeId,
                        UserName = doc.UserName,
                        MachineName = doc.MachineName,
                        Ip = doc.Ip,
                        Status = doc.Status,
                        CanHost = doc.CanHost,
                        DevicePriority = doc.DevicePriority,
                        LastSeen = doc.LastSeen.ToString("o"),
                        LeaseExpire = doc.LeaseExpire.ToString("o"),
                        StartedAt = doc.StartedAt.ToString("o"),
                        UpdatedAt = doc.UpdatedAt.ToString("o"),
                    });
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[MongoLeaderService] GetAliveNodes FAIL: {ex.Message}");
            }

            return result;
        }

        public async Task RenewLeaseAsync(string nodeId)
        {
            if (!IsInitialized || _collection == null) return;

            try
            {
                var filter = Builders<MongoNodeDoc>.Filter.Eq(n => n.NodeId, nodeId)
                    & Builders<MongoNodeDoc>.Filter.Eq(n => n.Status, "active");

                var now = DateTime.UtcNow;
                var update = Builders<MongoNodeDoc>.Update
                    .Set(n => n.LastSeen, now)
                    .Set(n => n.LeaseExpire, now.AddSeconds(LeaderElectionConstants.LeaseSeconds))
                    .Set(n => n.UpdatedAt, now);

                await _collection.UpdateOneAsync(filter, update);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[MongoLeaderService] RenewLease FAIL: {ex.Message}");
            }
        }

        public async Task MarkShutdownAsync(string nodeId)
        {
            if (!IsInitialized || _collection == null) return;

            try
            {
                var filter = Builders<MongoNodeDoc>.Filter.Eq(n => n.NodeId, nodeId);

                var now = DateTime.UtcNow;
                var update = Builders<MongoNodeDoc>.Update
                    .Set(n => n.Status, "shutdown")
                    .Set(n => n.LeaseExpire, now)
                    .Set(n => n.UpdatedAt, now);

                await _collection.UpdateOneAsync(filter, update);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[MongoLeaderService] MarkShutdown FAIL: {ex.Message}");
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
        }

        // ── MongoDB document model ──

        [BsonIgnoreExtraElements]
        private class MongoNodeDoc
        {
            public string NodeId { get; set; } = "";
            public string UserName { get; set; } = "";
            public string MachineName { get; set; } = "";
            public string Ip { get; set; } = "";
            public string Status { get; set; } = "active";
            public bool CanHost { get; set; } = true;
            public int DevicePriority { get; set; } = 1;
            public DateTime StartedAt { get; set; }
            public DateTime LastSeen { get; set; }
            public DateTime LeaseExpire { get; set; }
            public DateTime UpdatedAt { get; set; }
        }
    }
}
