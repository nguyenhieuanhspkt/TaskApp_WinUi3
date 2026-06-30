using System;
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
            if (registry == null)
            {
                await BecomeHostAsync(registryPath);
                return;
            }

            if (registry.Status == "active")
            {
                bool hostAlive = await PingHostAsync(registry.CurrentHostIp);
                if (hostAlive)
                {
                    Mode = "client";
                    IsHost = false;
                    HostBaseUrl = $"http://{registry.CurrentHostIp}";
                    return;
                }
            }

            if (registry.Status == "shutdown" && !string.IsNullOrEmpty(registry.NextHostIp))
            {
                bool successorAlive = await PingHostAsync(registry.NextHostIp);
                if (successorAlive)
                {
                    Mode = "client";
                    IsHost = false;
                    HostBaseUrl = $"http://{registry.NextHostIp}";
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
            IsHost = true;
            Mode = "host";
            string myIp = ConfigLoader.GetMyIp();
            HostBaseUrl = $"http://{myIp}:{ConfigLoader.ApiPort}";

            var registry = new LeaderRegistry
            {
                CurrentHost = ConfigLoader.CurrentUser,
                CurrentHostIp = $"{myIp}:{ConfigLoader.ApiPort}",
                Status = "active",
                StartedAt = DateTime.Now.ToString("o"),
                UpdatedAt = DateTime.Now.ToString("o")
            };
            WriteRegistry(registryPath, registry);
            await Task.CompletedTask;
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
