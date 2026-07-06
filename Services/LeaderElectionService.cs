using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public class LeaderElectionService
    {
        public static LeaderElectionService? Current { get; private set; }
        public static string CurrentNodeId { get; private set; } = "";

        private static readonly Random _rng = new();

        private readonly PeerTracker _peerTracker = new();
        private CancellationTokenSource? _loopCts;
        private bool _loopRunning;
        private readonly SemaphoreSlim _reconcileLock = new(1, 1);

        private DateTime _lastLeaseRenew = DateTime.MinValue;
        private DateTime _lastReconcile = DateTime.MinValue;
        private DateTime _lastLanCheck = DateTime.MinValue;
        private const int LeaseRenewIntervalMs = 5400000; // 90 minutes
        private const int ReconcileIntervalMs = 10000; // 10 seconds
        private const int LanCheckIntervalMs = 120000; // 2 minutes
        private string _startedAt = "";

        private ILeaderElectionDb _db;
        private string? _currentHostNodeId;
        private string? _currentHostIp;

        public bool IsInitialized { get; private set; }
        public bool IsLanConnected { get; private set; }
        public bool IsHost { get; private set; }
        public string Mode { get; private set; } = "standalone";
        public string? HostBaseUrl { get; private set; }
        public string? HostUserName { get; private set; }
        public string? HostMachineName { get; private set; }
        public string? HostIpAddress { get; private set; }

        public event Action<string>? ModeChanged;

        public List<NodeInfo> LastNodeSnapshot { get; private set; } = [];

        private readonly string _myNodeId;
        private readonly string _myUserName;
        private readonly string _myMachineName;
        private readonly string _myIp;

        public LeaderElectionService(ILeaderElectionDb db)
        {
            Current = this;
            _db = db;
            _myUserName = ConfigLoader.CurrentUser;
            _myMachineName = Environment.MachineName;
            _myIp = ConfigLoader.GetMyIp();
            string macHash = ConfigLoader.GetMacHash();
            _myNodeId = $"{_myUserName}_{_myMachineName}_{macHash}";
            CurrentNodeId = _myNodeId;
        }

        public async Task InitializeAsync()
        {
            IsLanConnected = await PingAnchorAsync();
            if (!IsLanConnected)
            {
                Mode = "standalone";
                IsHost = false;
                HostBaseUrl = null;
                IsInitialized = true;
                return;
            }

            if (!_db.IsInitialized)
            {
                Mode = "standalone";
                IsInitialized = true;
                return;
            }

            bool dbOk = await _db.TestConnectionAsync();
            if (!dbOk)
            {
                Mode = "standalone";
                IsHost = false;
                HostBaseUrl = null;
                IsInitialized = true;
                return;
            }

            NodeInfo myNode = BuildSelfNode("active");
            await _db.HeartbeatAsync(myNode);

            var alive = await _db.GetAliveNodesAsync();
            var leader = ResolveLeader(alive);

            if (leader != null && leader.NodeId != _myNodeId)
            {
                bool reachable = await PingHostAsync($"{leader.Ip}:{ConfigLoader.ApiPort}");
                if (!reachable)
                {
                    alive = alive.Where(n => n.NodeId != leader.NodeId).ToList();
                    leader = ResolveLeader(alive);
                }
            }

            ApplyMode(leader);

            _lastReconcile = DateTime.UtcNow;
            if (IsHost)
                _lastLeaseRenew = DateTime.UtcNow;
            _lastLanCheck = DateTime.UtcNow;

            StartReconciliationLoop();
            IsInitialized = true;
        }

        public async Task PrepareShutdownAsync()
        {
            if (_loopRunning)
            {
                _loopCts?.Cancel();
                await Task.Delay(200);
                _loopRunning = false;
            }

            if (_db.IsInitialized && !string.IsNullOrEmpty(_myNodeId))
            {
                await _db.MarkShutdownAsync(_myNodeId);
            }
        }

        public async Task SwitchBackendAsync(ILeaderElectionDb newDb)
        {
            if (_loopRunning)
            {
                _loopCts?.Cancel();
                await Task.Delay(200);
                _loopRunning = false;
            }

            if (_db.IsInitialized && !string.IsNullOrEmpty(_myNodeId))
            {
                await _db.MarkShutdownAsync(_myNodeId);
            }

            Mode = "standalone";
            IsHost = false;
            HostBaseUrl = null;
            IsInitialized = false;
            _startedAt = "";
            _currentHostNodeId = null;
            _currentHostIp = null;

            _db = newDb;
        }

        public void RecordClientActivity(string username, string ip)
        {
            _peerTracker.RecordActivity(username, ip);
        }

        public void UpdateRegistryActiveClients()
        {
        }

        public async Task ReconcileNowAsync()
        {
            if (!IsLanConnected || !_db.IsInitialized) return;

            await _reconcileLock.WaitAsync();
            try
            {
                var alive = await _db.GetAliveNodesAsync();
                LastNodeSnapshot = alive;
                var leader = ResolveLeader(alive);

                // Sticky guard: if currently client and DB says we should be host,
                // verify current host is actually dead before self-promoting
                if (Mode == "client" && leader?.NodeId == _myNodeId && !string.IsNullOrEmpty(_currentHostIp))
                {
                    bool hostReachable = await PingHostAsync($"{_currentHostIp}:{ConfigLoader.ApiPort}");
                    if (hostReachable)
                    {
                        return; // stay client, current host still alive
                    }
                }

                ApplyMode(leader);
            }
            finally
            {
                _reconcileLock.Release();
            }
        }

        private void StartReconciliationLoop()
        {
            _loopCts?.Cancel();
            _loopCts = new CancellationTokenSource();
            _loopRunning = true;
            var token = _loopCts.Token;

            _ = Task.Run(async () =>
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        // 1. Host-only: renew lease every 90 minutes
                        if (IsHost && _db.IsInitialized)
                        {
                            if ((DateTime.UtcNow - _lastLeaseRenew).TotalMilliseconds >= LeaseRenewIntervalMs)
                            {
                                await _db.RenewLeaseAsync(_myNodeId);
                                _lastLeaseRenew = DateTime.UtcNow;
                            }
                        }

                        // 2. Reconcile every 30s: query alive + sticky guard + apply mode
                        if ((DateTime.UtcNow - _lastReconcile).TotalMilliseconds >= ReconcileIntervalMs)
                        {
                            await _reconcileLock.WaitAsync(token);
                            try
                            {
                                if (_db.IsInitialized)
                                {
                                    var alive = await _db.GetAliveNodesAsync();
                                    LastNodeSnapshot = alive;
                                    var leader = ResolveLeader(alive);

                                    bool shouldApply = true;
                                    if (Mode == "client" && leader?.NodeId == _myNodeId && !string.IsNullOrEmpty(_currentHostIp))
                                    {
                                        bool hostReachable = await PingHostAsync($"{_currentHostIp}:{ConfigLoader.ApiPort}");
                                        if (hostReachable)
                                            shouldApply = false;
                                    }

                                    if (shouldApply)
                                        ApplyMode(leader);
                                }
                            }
                            finally
                            {
                                _reconcileLock.Release();
                            }
                            _lastReconcile = DateTime.UtcNow;
                        }

                        // 3. LAN anchor check every 2 minutes
                        if ((DateTime.UtcNow - _lastLanCheck).TotalMilliseconds >= LanCheckIntervalMs)
                        {
                            _lastLanCheck = DateTime.UtcNow;
                            bool lanOk = await PingAnchorAsync();
                            if (!lanOk)
                            {
                                Debug.WriteLine($"[LeaderElection] Mất LAN, chuyển standalone");
                                if (_db.IsInitialized)
                                    await _db.MarkShutdownAsync(_myNodeId);
                                StopReconciliationLoop();
                                ApplyMode(null);
                                return;
                            }
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[LeaderElection] Loop error: {ex.Message}");
                    }

                    try
                    {
                        await Task.Delay(3000, token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }

                _loopRunning = false;
            }, token);
        }

        private void StopReconciliationLoop()
        {
            _loopCts?.Cancel();
            _loopRunning = false;
        }

        private void ApplyMode(NodeInfo? leader)
        {
            string newMode;
            bool newIsHost;
            string? newHostUrl;

            if (leader == null)
            {
                newMode = "standalone";
                newIsHost = false;
                newHostUrl = null;
            }
            else if (leader.NodeId == _myNodeId)
            {
                newMode = "host";
                newIsHost = true;
                newHostUrl = $"http://{_myIp}:{ConfigLoader.ApiPort}";
            }
            else
            {
                newMode = "client";
                newIsHost = false;
                newHostUrl = $"http://{leader.Ip}:{ConfigLoader.ApiPort}";
            }

            if (newMode == Mode && newIsHost == IsHost && newHostUrl == HostBaseUrl)
            {
                if (newMode == "client" && leader != null)
                {
                    _currentHostNodeId = leader.NodeId;
                    _currentHostIp = leader.Ip;
                    HostUserName = leader.UserName;
                    HostMachineName = leader.MachineName;
                    HostIpAddress = leader.Ip;
                }
                return;
            }

            string oldMode = Mode;

            if (newMode == "host" && oldMode != "host")
                Debug.WriteLine($"[LeaderElection] {_myNodeId} trở thành HOST");
            else if (newMode == "client" && oldMode == "host")
                Debug.WriteLine($"[LeaderElection] {_myNodeId} tự demotion → CLIENT");
            else if (newMode != oldMode)
                Debug.WriteLine($"[LeaderElection] {_myNodeId}: {oldMode} → {newMode}");

            Mode = newMode;
            IsHost = newIsHost;
            HostBaseUrl = newHostUrl;

            if (newMode == "client" && leader != null)
            {
                _currentHostNodeId = leader.NodeId;
                _currentHostIp = leader.Ip;
                HostUserName = leader.UserName;
                HostMachineName = leader.MachineName;
                HostIpAddress = leader.Ip;
            }
            else if (newMode == "host")
            {
                _currentHostNodeId = _myNodeId;
                _currentHostIp = _myIp;
                HostUserName = _myUserName;
                HostMachineName = _myMachineName;
                HostIpAddress = _myIp;
            }
            else
            {
                _currentHostNodeId = null;
                _currentHostIp = null;
                HostUserName = null;
                HostMachineName = null;
                HostIpAddress = null;
            }

            ModeChanged?.Invoke(newMode);
        }

        public bool IsStillLeader(List<NodeInfo> alive)
        {
            var leader = ResolveLeader(alive);
            return leader?.NodeId == _myNodeId;
        }

        public static NodeInfo? ResolveLeader(List<NodeInfo> alive)
        {
            var reps = alive
                .Where(n => n.CanHost && n.Status != "shutdown")
                .GroupBy(n => n.UserName, StringComparer.OrdinalIgnoreCase)
                .Select(g => g
                    .OrderBy(n => n.DevicePriority)
                    .ThenBy(n => n.Ip, StringComparer.Ordinal)
                    .ThenBy(n => n.NodeId, StringComparer.Ordinal)
                    .First())
                .ToList();

            return reps
                .OrderBy(n => GetUserPriority(n.UserName))
                .ThenBy(n => n.Ip, StringComparer.Ordinal)
                .ThenBy(n => n.NodeId, StringComparer.Ordinal)
                .FirstOrDefault();
        }

        public static int GetUserPriority(string username)
        {
            return username?.ToLowerInvariant() switch
            {
                "hieuna" => 1,
                "chinvn" => 2,
                "hoangbh" => 3,
                "kietnht" => 4,
                _ => 99
            };
        }

        private NodeInfo BuildSelfNode(string status)
        {
            if (string.IsNullOrEmpty(_startedAt))
                _startedAt = DateTime.UtcNow.ToString("o");

            string now = DateTime.UtcNow.ToString("o");
            return new NodeInfo
            {
                NodeId = _myNodeId,
                UserName = _myUserName,
                MachineName = _myMachineName,
                Ip = _myIp,
                Status = status,
                LastSeen = now,
                LeaseExpire = DateTime.UtcNow.AddSeconds(LeaderElectionConstants.LeaseSeconds).ToString("o"),
                CanHost = true,
                DevicePriority = 1,
                StartedAt = _startedAt,
                UpdatedAt = now
            };
        }

        private static async Task<bool> PingAnchorAsync()
        {
            string ip = ConfigLoader.AnchorIp;
            if (string.IsNullOrEmpty(ip) || ip == "0.0.0.0") return false;

            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(ip, 3000);
                Debug.WriteLine($"[PingAnchor] Ping {ip}: status={reply.Status}, roundtrip={reply.RoundtripTime}ms");
                return reply.Status == IPStatus.Success;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PingAnchor] Ping {ip} EXCEPTION: {ex.Message}");
                return false;
            }
        }

        public static async Task<bool> PingHostAsync(string hostIpPort)
        {
            if (string.IsNullOrEmpty(hostIpPort)) return false;

            try
            {
                string ip = hostIpPort.Contains(':') ? hostIpPort.Split(':')[0] : hostIpPort;
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(ip, 1000);
                if (reply.Status != IPStatus.Success) return false;

                string url = hostIpPort.Contains(':')
                    ? $"http://{hostIpPort}/api/ping"
                    : $"http://{hostIpPort}:{ConfigLoader.ApiPort}/api/ping";
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
                var response = await http.GetAsync(url);
                return response.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }

        private static string? GetOneDriveRootPath()
        {
            try
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                if (!string.IsNullOrEmpty(userSettings.LocalRootPath) && System.IO.Directory.Exists(userSettings.LocalRootPath))
                    return userSettings.LocalRootPath;
            }
            catch { }

            return ConfigLoader.GetPathForCurrentUser();
        }
    }
}
