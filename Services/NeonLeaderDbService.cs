using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public class NeonLeaderDbService : ILeaderElectionDb, IDisposable
    {
        private readonly IDatabaseService _db;
        private readonly LeaderDbService _leaderDb;
        private bool _disposed;

        public bool IsConnected => _db.IsConnected;
        public bool IsInitialized => _db.IsInitialized;
        public string? LastError => _db.LastError;
        public event EventHandler<bool>? ConnectionStateChanged
        {
            add => _db.ConnectionStateChanged += value;
            remove => _db.ConnectionStateChanged -= value;
        }

        public NeonLeaderDbService(IDatabaseService databaseService)
        {
            _db = databaseService;
            _leaderDb = new LeaderDbService(databaseService);
        }

        public async Task<bool> TestConnectionAsync()
        {
            return await _leaderDb.TestConnectionAsync();
        }

        public async Task<bool> ReinitializeAsync()
        {
            return await _db.ReinitializeAsync();
        }

        public async Task HeartbeatAsync(NodeInfo node)
        {
            await _leaderDb.HeartbeatAsync(node);
        }

        public async Task<List<NodeInfo>> GetAliveNodesAsync()
        {
            return await _leaderDb.GetAliveNodesAsync();
        }

        public async Task RenewLeaseAsync(string nodeId)
        {
            await _leaderDb.RenewLeaseAsync(nodeId);
        }

        public async Task MarkShutdownAsync(string nodeId)
        {
            await _leaderDb.MarkShutdownAsync(nodeId);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_db is IDisposable disposable)
                disposable.Dispose();
        }
    }
}
