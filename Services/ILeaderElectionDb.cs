using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public interface ILeaderElectionDb
    {
        bool IsConnected { get; }
        bool IsInitialized { get; }
        string? LastError { get; }
        event EventHandler<bool>? ConnectionStateChanged;

        Task<bool> TestConnectionAsync();
        Task<bool> ReinitializeAsync();
        Task HeartbeatAsync(NodeInfo node);
        Task<List<NodeInfo>> GetAliveNodesAsync();
        Task RenewLeaseAsync(string nodeId);
        Task MarkShutdownAsync(string nodeId);
    }
}
