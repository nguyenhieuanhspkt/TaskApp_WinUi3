using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Helpers;

namespace TaskApp_WinUI3.Services
{
    public class LeaderElectionService
    {
        public static LeaderElectionService? Current { get; private set; }

        private readonly PeerTracker _peerTracker = new();
        private static readonly Random _rng = new();

        public LeaderElectionService()
        {
            Current = this;
        }
        private static readonly string RegistryFileName = "leader_registry.json";

        public bool IsLanConnected { get; private set; }
        public bool IsHost { get; private set; }
        public string Mode { get; private set; } = "standalone";
        public string? HostBaseUrl { get; private set; }

        public async Task InitializeAsync()
        {
            IsLanConnected = await PingAnchorAsync();
            if (!IsLanConnected)
            {
                Mode = "standalone";
                return;
            }

            string? registryPath = GetRegistryPath();
            if (registryPath == null)
            {
                Mode = "standalone";
                return;
            }

            var registry = ReadRegistry(registryPath);
            if (registry != null && registry.Status == "electing")
            {
                // Registry còn sót "electing" từ lần chạy trước (crash)
                // Nếu là claim của mình -> tiếp tục, nếu của người khác -> xử lý
                if (!string.Equals(registry.CurrentHost, ConfigLoader.CurrentUser, StringComparison.OrdinalIgnoreCase))
                    Debug.WriteLine($"[LeaderElection] Registry còn 'electing' từ {registry.CurrentHost}, chờ sync...");
            }

            if (registry == null || registry.Status == "electing")
            {
                await BecomeHostAsync(registryPath);
                return;
            }

            if (registry.Status == "active")
            {
                // Nếu chính mình là host đang active (từ lần trước), refresh
                if (string.Equals(registry.CurrentHost, ConfigLoader.CurrentUser, StringComparison.OrdinalIgnoreCase))
                {
                    string myIp = ConfigLoader.GetMyIp();
                    string myHostPort = $"{myIp}:{ConfigLoader.ApiPort}";
                    IsHost = true;
                    Mode = "host";
                    HostBaseUrl = $"http://{myHostPort}";
                    registry.CurrentHostIp = myHostPort;
                    registry.UpdatedAt = DateTime.Now.ToString("o");
                    WriteRegistry(registryPath, registry);
                    Debug.WriteLine($"[LeaderElection] Tiếp tục làm HOST (từ registry cũ)");
                    return;
                }

                bool hostAlive = await PingHostAsync(registry.CurrentHostIp);
                if (hostAlive)
                {
                    Mode = "client";
                    IsHost = false;
                    HostBaseUrl = $"http://{registry.CurrentHostIp}";
                    Debug.WriteLine($"[LeaderElection] Kết nối HOST ({registry.CurrentHost}) thành công → Client");
                    return;
                }
                Debug.WriteLine($"[LeaderElection] Host {registry.CurrentHost} không phản hồi, tiến hành bầu cử...");
            }

            if (registry.Status == "shutdown" && !string.IsNullOrEmpty(registry.NextHostIp))
            {
                bool successorAlive = await PingHostAsync(registry.NextHostIp);
                if (successorAlive)
                {
                    Mode = "client";
                    IsHost = false;
                    HostBaseUrl = $"http://{registry.NextHostIp}";
                    Debug.WriteLine($"[LeaderElection] Kết nối successor ({registry.NextHost}) thành công → Client");
                    return;
                }
            }

            await BecomeHostAsync(registryPath);
        }

        public async Task PrepareShutdownAsync()
        {
            if (!IsHost) return;

            string? successor = _peerTracker.GetBestSuccessor(ConfigLoader.CurrentUser);
            string? successorIp = successor != null ? _peerTracker.GetClientIp(successor) : null;

            string? registryPath = GetRegistryPath();
            if (registryPath == null) return;

            var registry = new LeaderRegistry
            {
                CurrentHost = ConfigLoader.CurrentUser,
                CurrentHostIp = $"{ConfigLoader.GetMyIp()}:{ConfigLoader.ApiPort}",
                Status = "shutdown",
                NextHost = successor ?? "",
                NextHostIp = successorIp != null ? $"{successorIp}:{ConfigLoader.ApiPort}" : "",
                UpdatedAt = DateTime.Now.ToString("o"),
                ActiveClients = _peerTracker.Snapshot()
                    .ToDictionary(kvp => kvp.Key, kvp => new Models.ClientInfo
                    {
                        Ip = kvp.Value.Ip,
                        LastSeen = kvp.Value.LastSeen.ToString("o")
                    })
            };

            WriteRegistry(registryPath, registry);
            await Task.CompletedTask;
        }

        public void RecordClientActivity(string username, string ip)
        {
            _peerTracker.RecordActivity(username, ip);
        }

        public void UpdateRegistryActiveClients()
        {
            string? registryPath = GetRegistryPath();
            if (registryPath == null) return;

            var registry = ReadRegistry(registryPath);
            if (registry == null) return;

            var activeClients = _peerTracker.GetActiveClients();
            registry.ActiveClients = _peerTracker.Snapshot()
                .ToDictionary(kvp => kvp.Key, kvp => new Models.ClientInfo
                {
                    Ip = kvp.Value.Ip,
                    LastSeen = kvp.Value.LastSeen.ToString("o")
                });
            registry.UpdatedAt = DateTime.Now.ToString("o");
            WriteRegistry(registryPath, registry);
        }

        private async Task BecomeHostAsync(string registryPath)
        {
            string myIp = ConfigLoader.GetMyIp();
            string myHostPort = $"{myIp}:{ConfigLoader.ApiPort}";
            string myUser = ConfigLoader.CurrentUser;

            // Phase 1: Write "electing" claim — báo hiệu cho máy khác biết ta đang ứng cử
            Debug.WriteLine($"[LeaderElection] Phase 1: Ghi 'electing' cho {myUser} @ {myHostPort}");
            WriteRegistry(registryPath, new LeaderRegistry
            {
                CurrentHost = myUser,
                CurrentHostIp = myHostPort,
                Status = "electing",
                StartedAt = DateTime.Now.ToString("o"),
                UpdatedAt = DateTime.Now.ToString("o")
            });

            // Phase 2: Chờ OneDrive sync + random jitter (2-5s) để tránh race
            int jitter = _rng.Next(2000, 5001);
            Debug.WriteLine($"[LeaderElection] Phase 2: Chờ {jitter}ms cho OneDrive sync...");
            await Task.Delay(jitter);

            // Phase 3: Đọc lại registry sau khi chờ sync
            var registry = ReadRegistry(registryPath);

            if (registry != null)
            {
                // Nếu có máy khác đã ghi "active" trước → làm Client
                if (registry.Status == "active" &&
                    !string.Equals(registry.CurrentHost, myUser, StringComparison.OrdinalIgnoreCase))
                {
                    IsHost = false;
                    Mode = "client";
                    HostBaseUrl = $"http://{registry.CurrentHostIp}";
                    Debug.WriteLine($"[LeaderElection] Phase 3: Phát hiện HOST ({registry.CurrentHost}) đã active, chuyển Client");
                    return;
                }

                // Kiểm tra: claim này có phải của chính mình không?
                string regIp = registry.CurrentHostIp?.Split(':')[0] ?? "";
                bool isMyClaim = string.Equals(registry.CurrentHost, myUser, StringComparison.OrdinalIgnoreCase)
                              && string.Equals(regIp, myIp, StringComparison.Ordinal);

                if (!isMyClaim)
                {
                    // Có máy khác đang electing → so sánh priority để quyết định
                    bool shouldYield;
                    int myPriority = GetHostPriority(myUser);
                    int otherPriority = GetHostPriority(registry.CurrentHost);
                    if (myPriority != otherPriority)
                    {
                        shouldYield = myPriority > otherPriority;
                    }
                    else
                    {
                        // Cùng user → so sánh IP (IP thấp hơn ưu tiên)
                        shouldYield = string.Compare(myIp, registry.CurrentHostIp.Split(':')[0], StringComparison.Ordinal) > 0;
                    }

                    if (shouldYield)
                    {
                        Debug.WriteLine($"[LeaderElection] Phase 3: {registry.CurrentHost} được ưu tiên hơn, nhường...");
                        await Task.Delay(3000);
                        registry = ReadRegistry(registryPath);
                        if (registry != null && registry.Status == "active")
                        {
                            IsHost = false;
                            Mode = "client";
                            HostBaseUrl = $"http://{registry.CurrentHostIp}";
                            Debug.WriteLine($"[LeaderElection] Phase 3: {registry.CurrentHost} đã lên HOST, chuyển Client");
                            return;
                        }
                    }
                    // else: ta có tên thấp hơn → tiếp tục lên host
                }
            }

            // Phase 4: Ghi "active" — chính thức trở thành HOST
            IsHost = true;
            Mode = "host";
            HostBaseUrl = $"http://{myIp}:{ConfigLoader.ApiPort}";
            WriteRegistry(registryPath, new LeaderRegistry
            {
                CurrentHost = myUser,
                CurrentHostIp = myHostPort,
                Status = "active",
                StartedAt = DateTime.Now.ToString("o"),
                UpdatedAt = DateTime.Now.ToString("o")
            });
            Debug.WriteLine($"[LeaderElection] Phase 4: {myUser} chính thức trở thành HOST @ {myHostPort}");
        }

        private static int GetHostPriority(string username)
        {
            // Priority càng thấp (số nhỏ) càng ưu tiên làm host
            return username?.ToLowerInvariant() switch
            {
                "hieuna" => 1,
                "chinvn" => 2,
                "hoangbh" => 3,
                "kietnht" => 4,
                _ => 99
            };
        }

        private static async Task<bool> PingAnchorAsync()
        {
            string ip = ConfigLoader.AnchorIp;
            if (string.IsNullOrEmpty(ip) || ip == "0.0.0.0") return false;

            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(ip, 2000);
                return reply.Status == IPStatus.Success;
            }
            catch
            {
                return false;
            }
        }

        private static async Task<bool> PingHostAsync(string hostIpPort)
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

        private static string? GetRegistryPath()
        {
            string? root = GetOneDriveRootPath();
            return root != null ? Path.Combine(root, RegistryFileName) : null;
        }

        private static string? GetOneDriveRootPath()
        {
            try
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                if (!string.IsNullOrEmpty(userSettings.LocalRootPath) && Directory.Exists(userSettings.LocalRootPath))
                    return userSettings.LocalRootPath;
            }
            catch { }

            return ConfigLoader.GetPathForCurrentUser();
        }

        private static readonly int RegistryRetryCount = 3;
        private static readonly int RegistryRetryDelayMs = 200;

        private static LeaderRegistry? ReadRegistry(string path)
        {
            if (!File.Exists(path)) return null;
            for (int i = 0; i < RegistryRetryCount; i++)
            {
                try
                {
                    string json = File.ReadAllText(path);
                    return JsonSerializer.Deserialize<LeaderRegistry>(json);
                }
                catch (IOException) when (i < RegistryRetryCount - 1)
                {
                    Thread.Sleep(RegistryRetryDelayMs);
                }
                catch
                {
                    return null;
                }
            }
            return null;
        }

        private static void WriteRegistry(string path, LeaderRegistry registry)
        {
            string json = JsonSerializer.Serialize(registry, new JsonSerializerOptions { WriteIndented = true });
            for (int i = 0; i < RegistryRetryCount; i++)
            {
                try
                {
                    string? dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(path, json);
                    return;
                }
                catch (IOException) when (i < RegistryRetryCount - 1)
                {
                    Thread.Sleep(RegistryRetryDelayMs);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[LeaderElection] Lỗi ghi registry: {ex.Message}");
                    return;
                }
            }
        }
    }
}
