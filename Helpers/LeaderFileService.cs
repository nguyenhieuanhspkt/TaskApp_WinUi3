using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Helpers
{
    public class LeaderFileService
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        private static readonly int RetryCount = 3;
        private static readonly int RetryDelayMs = 200;

        private List<NodeInfo>? _cachedNodes;
        private DateTime _cacheExpire = DateTime.MinValue;
        private readonly object _cacheLock = new();
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMilliseconds(200);

        private string? _rootPath;

        public LeaderFileService(string? rootPath)
        {
            _rootPath = rootPath;
        }

        public void SetRootPath(string? rootPath)
        {
            _rootPath = rootPath;
        }

        public string? GetLeaderFolderPath()
        {
            if (string.IsNullOrEmpty(_rootPath)) return null;
            return Path.Combine(_rootPath, "leader");
        }

        public string? GetNodeFilePath(string nodeId)
        {
            string? folder = GetLeaderFolderPath();
            return folder != null ? Path.Combine(folder, $"node_{nodeId}.json") : null;
        }

        public async Task WriteSelfNodeAsync(NodeInfo node)
        {
            string? path = GetNodeFilePath(node.NodeId);
            if (path == null) return;

            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            string json = JsonSerializer.Serialize(node, JsonOptions);

            for (int i = 0; i < RetryCount; i++)
            {
                try
                {
                    string tempPath = path + ".tmp";
                    await File.WriteAllTextAsync(tempPath, json);
                    File.Move(tempPath, path, overwrite: true);
                    InvalidateCache();
                    return;
                }
                catch (IOException) when (i < RetryCount - 1)
                {
                    await Task.Delay(RetryDelayMs);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[LeaderFile] Lỗi ghi {node.NodeId}: {ex.Message}");
                    return;
                }
            }
        }

        public async Task<List<NodeInfo>> LoadAllNodesAsync()
        {
            if (DateTime.UtcNow < _cacheExpire && _cachedNodes != null)
                return _cachedNodes;

            string? folder = GetLeaderFolderPath();
            if (folder == null || !Directory.Exists(folder))
                return [];

            var result = new List<NodeInfo>();

            foreach (string filePath in Directory.GetFiles(folder, "node_*.json")
                .Where(f => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    string json = await File.ReadAllTextAsync(filePath);
                    var node = JsonSerializer.Deserialize<NodeInfo>(json, JsonOptions);
                    if (node != null) result.Add(node);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[LeaderFile] Bỏ qua file lỗi {filePath}: {ex.Message}");
                }
            }

            lock (_cacheLock)
            {
                _cachedNodes = result;
                _cacheExpire = DateTime.UtcNow + CacheDuration;
            }

            return result;
        }

        public async Task<List<NodeInfo>> GetAliveNodesAsync()
        {
            var all = await LoadAllNodesAsync();
            var now = DateTime.UtcNow;

            return all.Where(n =>
                n.Status == "active" &&
                DateTime.TryParse(n.LeaseExpire, null, System.Globalization.DateTimeStyles.RoundtripKind, out var expire) &&
                expire > now
            ).ToList();
        }

        public async Task MarkShutdownAsync(string nodeId)
        {
            var node = new NodeInfo
            {
                NodeId = nodeId,
                Status = "shutdown",
                LeaseExpire = DateTime.UtcNow.AddSeconds(-1).ToString("o"),
                UpdatedAt = DateTime.UtcNow.ToString("o")
            };
            await WriteSelfNodeAsync(node);
        }

        public void InvalidateCache()
        {
            lock (_cacheLock)
            {
                _cacheExpire = DateTime.MinValue;
            }
        }
    }
}
