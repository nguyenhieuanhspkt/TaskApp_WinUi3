using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    /// <summary>Nguồn dữ liệu NAS.</summary>
    public enum NasSource { None, Relay, Backup }

    public class NasLoadResult
    {
        public NasSource Source { get; set; } = NasSource.None;
        public List<TaskItem> Tasks { get; set; } = [];
        public string Message { get; set; } = string.Empty;
    }

    /// <summary>
    /// Làm việc với dữ liệu hồ sơ qua NAS theo 2 chế độ (tương thích TaskApp_Tauri):
    ///  1. NAS Relay: gửi yêu cầu ký HMAC-SHA256 vào &lt;NAS&gt;\_taskapp_relay\inbox, Host 24/7 trả kết quả ở outbox.
    ///  2. NAS dự phòng: đọc bản sao lưu JSON mới nhất (tasks_{năm}_{yyyyMMdd_HHmmss}.json) do Tauri xuất ra.
    /// </summary>
    public class NasDataService
    {
        private const string RelayDirName = "_taskapp_relay";
        private const int HeartbeatMaxAgeSecs = 30;
        private const int WaitTimeoutMs = 15_000;

        private static readonly JsonSerializerOptions ReadOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString
        };

        // Rust serde_json không escape ký tự non-ASCII → dùng encoder tương đương để HMAC khớp từng byte.
        private static readonly JsonSerializerOptions WireOptions = new()
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(ConfigLoader.NasSharePath) ||
            !string.IsNullOrWhiteSpace(ConfigLoader.NasBackupPath);

        private static string? RelayDir =>
            string.IsNullOrWhiteSpace(ConfigLoader.NasSharePath)
                ? null
                : Path.Combine(ConfigLoader.NasSharePath.Trim(), RelayDirName);

        private static string? BackupDir
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(ConfigLoader.NasBackupPath))
                    return ConfigLoader.NasBackupPath.Trim();
                if (!string.IsNullOrWhiteSpace(ConfigLoader.NasSharePath))
                    return Path.Combine(ConfigLoader.NasSharePath.Trim(), "backup");
                return null;
            }
        }

        /// <summary>Thử NAS Relay trước, rồi tới NAS dự phòng.</summary>
        public async Task<NasLoadResult> LoadTasksAsync()
        {
            var errors = new List<string>();

            try
            {
                var relay = await Task.Run(LoadTasksViaRelay);
                if (relay != null)
                    return new NasLoadResult { Source = NasSource.Relay, Tasks = relay, Message = "NAS Relay" };
                errors.Add("NAS Relay: Host không hoạt động hoặc chưa cấu hình NasSharePath");
            }
            catch (Exception ex)
            {
                errors.Add($"NAS Relay: {ex.Message}");
            }

            try
            {
                var backup = await Task.Run(LoadTasksFromBackup);
                if (backup != null)
                    return new NasLoadResult { Source = NasSource.Backup, Tasks = backup.Value.tasks, Message = backup.Value.info };
                errors.Add("NAS dự phòng: không tìm thấy bản sao lưu");
            }
            catch (Exception ex)
            {
                errors.Add($"NAS dự phòng: {ex.Message}");
            }

            return new NasLoadResult { Message = string.Join("; ", errors) };
        }

        /// <summary>Thêm hồ sơ mới qua NAS Relay.</summary>
        public Task<bool> InsertTaskAsync(TaskItem task) => Task.Run(() =>
        {
            string? relayDir = RelayDir;
            if (relayDir == null || !IsHeartbeatAlive(relayDir)) return false;
            string taskJson = JsonSerializer.Serialize(task, WireOptions);
            Call(relayDir, "InsertTask", $"{{\"task\":{taskJson}}}");
            return true;
        });

        /// <summary>Cập nhật hồ sơ qua NAS Relay.</summary>
        public Task<bool> UpdateTaskAsync(TaskItem task) => Task.Run(() =>
        {
            string? relayDir = RelayDir;
            if (relayDir == null || !IsHeartbeatAlive(relayDir)) return false;
            string taskJson = JsonSerializer.Serialize(task, WireOptions);
            var res = Call(relayDir, "UpdateTask", $"{{\"task\":{taskJson}}}");
            return res.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.True;
        });

        /// <summary>Xóa hồ sơ qua NAS Relay.</summary>
        public Task<bool> DeleteTaskAsync(int year, int id) => Task.Run(() =>
        {
            string? relayDir = RelayDir;
            if (relayDir == null || !IsHeartbeatAlive(relayDir)) return false;
            var res = Call(relayDir, "DeleteTask", $"{{\"year\":{year},\"id\":{id}}}");
            return res.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.True;
        });

        // ============================ NAS RELAY ============================

        private List<TaskItem>? LoadTasksViaRelay()
        {
            string? relayDir = RelayDir;
            if (relayDir == null || !IsHeartbeatAlive(relayDir)) return null;

            var years = new List<int>();
            var yearsRes = Call(relayDir, "ListYears", null);
            foreach (var y in yearsRes.GetProperty("data").EnumerateArray())
                years.Add(y.GetInt32());

            var all = new List<TaskItem>();
            foreach (int year in years.OrderByDescending(y => y))
            {
                var res = Call(relayDir, "LoadTasksByYear", $"{{\"year\":{year}}}");
                var tasks = JsonSerializer.Deserialize<List<TaskItem>>(res.GetProperty("data").GetRawText(), ReadOptions);
                if (tasks == null) continue;
                foreach (var t in tasks)
                {
                    if (t.Year == 0) t.Year = year;
                    all.Add(t);
                }
            }
            Sort(all);
            return all;
        }

        private static bool IsHeartbeatAlive(string relayDir)
        {
            try
            {
                string hb = Path.Combine(relayDir, "heartbeat.json");
                if (!File.Exists(hb)) return false;
                using var doc = JsonDocument.Parse(File.ReadAllText(hb));
                long updated = doc.RootElement.GetProperty("updated_at_unix").GetInt64();
                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                return Math.Abs(now - updated) <= HeartbeatMaxAgeSecs;
            }
            catch
            {
                return false;
            }
        }

        /// <param name="opName">Tên RelayOp (serde adjacently tagged).</param>
        /// <param name="argsJson">JSON của args, null với biến thể unit (Ping, ListYears).</param>
        private static JsonElement Call(string relayDir, string opName, string? argsJson)
        {
            string inbox = Path.Combine(relayDir, "inbox");
            string outbox = Path.Combine(relayDir, "outbox");
            Directory.CreateDirectory(outbox);

            string reqId = $"{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}_{Convert.ToHexString(RandomNumberGenerator.GetBytes(10)).ToLowerInvariant()}";
            long created = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string host = JsonSerializer.Serialize(Environment.MachineName, WireOptions);
            string opJson = argsJson == null
                ? $"{{\"op\":\"{opName}\"}}"
                : $"{{\"op\":\"{opName}\",\"args\":{argsJson}}}";

            string head = $"\"req_id\":\"{reqId}\",\"created_at_unix\":{created},\"client_host\":{host},\"op\":{opJson}";
            string hmac = TauriCryptoHelper.ComputeRelayHmacHex("{" + head + "}");
            string reqFile = "{" + head + $",\"hmac_hex\":\"{hmac}\"}}";

            string resName = $"{reqId}.res.json";
            string resPath = Path.Combine(outbox, resName);
            string reqPath = Path.Combine(inbox, $"{reqId}.req.json");

            // Đăng ký watcher trên outbox NAS TRƯỚC khi ghi yêu cầu để không lỡ phản hồi nhanh.
            using var signal = new ManualResetEventSlim(false);
            using var watcher = new FileSystemWatcher(outbox) { EnableRaisingEvents = false };
            try
            {
                watcher.Created += (_, e) => { if (e.Name != null && e.Name.Equals(resName, StringComparison.OrdinalIgnoreCase)) signal.Set(); };
                watcher.Renamed += (_, e) => { if (e.Name != null && e.Name.Equals(resName, StringComparison.OrdinalIgnoreCase)) signal.Set(); };
                watcher.Changed += (_, e) => { if (e.Name != null && e.Name.Equals(resName, StringComparison.OrdinalIgnoreCase)) signal.Set(); };
                watcher.EnableRaisingEvents = true;
            }
            catch { /* watcher lỗi → dùng polling */ }

            Directory.CreateDirectory(inbox);
            string tmp = reqPath + ".tmp";
            File.WriteAllText(tmp, reqFile, new UTF8Encoding(false));
            File.Move(tmp, reqPath, true);

            var deadline = DateTime.UtcNow.AddMilliseconds(WaitTimeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                signal.Wait(1000);
                signal.Reset();
                if (TryReadResponse(resPath, reqId, out var element, out var error))
                {
                    if (error != null) throw new InvalidOperationException(error);
                    return element;
                }
            }

            try { File.Delete(reqPath); } catch { }
            throw new TimeoutException("Máy Host NAS Relay không phản hồi trong 15 giây.");
        }

        private static bool TryReadResponse(string resPath, string reqId, out JsonElement result, out string? error)
        {
            result = default;
            error = null;
            string raw;
            try
            {
                if (!File.Exists(resPath)) return false;
                raw = File.ReadAllText(resPath, Encoding.UTF8);
            }
            catch { return false; }

            JsonDocument doc;
            try { doc = JsonDocument.Parse(raw); }
            catch { return false; } // đang ghi dở

            try { File.Delete(resPath); } catch { }

            using (doc)
            {
                var root = doc.RootElement;
                if (root.GetProperty("req_id").GetString() != reqId)
                {
                    error = "Mã phản hồi NAS Relay không khớp yêu cầu.";
                    return true;
                }

                // Canonical = toàn bộ tệp bỏ trường cuối `,"hmac_hex":"..."` (cùng thứ tự trường như serde).
                const string marker = ",\"hmac_hex\":\"";
                int idx = raw.LastIndexOf(marker, StringComparison.Ordinal);
                string provided = root.GetProperty("hmac_hex").GetString() ?? "";
                if (idx < 0 || !TauriCryptoHelper.VerifyRelayHmacHex(raw[..idx] + "}", provided))
                {
                    error = "Chữ ký HMAC của phản hồi NAS Relay không hợp lệ.";
                    return true;
                }

                if (!root.GetProperty("ok").GetBoolean())
                {
                    error = root.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String
                        ? e.GetString() : "Lỗi không xác định từ Host NAS Relay.";
                    return true;
                }

                result = root.GetProperty("result").Clone();
                return true;
            }
        }

        // ============================ NAS DỰ PHÒNG ============================

        private static (List<TaskItem> tasks, string info)? LoadTasksFromBackup()
        {
            string? dir = BackupDir;
            if (dir == null || !Directory.Exists(dir)) return null;

            var latestPerYear = new Dictionary<int, (string path, string stamp)>();
            foreach (string file in Directory.EnumerateFiles(dir, "tasks_*_*.json", SearchOption.AllDirectories))
            {
                var m = System.Text.RegularExpressions.Regex.Match(
                    Path.GetFileName(file), @"^tasks_(\d{4})_(\d{8}_\d{6})\.json$");
                if (!m.Success) continue;
                int year = int.Parse(m.Groups[1].Value);
                string stamp = m.Groups[2].Value;
                if (!latestPerYear.TryGetValue(year, out var cur) || string.CompareOrdinal(stamp, cur.stamp) > 0)
                    latestPerYear[year] = (file, stamp);
            }
            if (latestPerYear.Count == 0) return null;

            var all = new List<TaskItem>();
            foreach (var (year, (path, _)) in latestPerYear)
            {
                try
                {
                    var tasks = JsonSerializer.Deserialize<List<TaskItem>>(File.ReadAllText(path), ReadOptions);
                    if (tasks == null) continue;
                    foreach (var t in tasks)
                    {
                        if (t.Year == 0) t.Year = year;
                        all.Add(t);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[NAS Backup] Lỗi đọc {path}: {ex.Message}");
                }
            }
            if (all.Count == 0) return null;
            Sort(all);
            string newest = latestPerYear.Values.Max(v => v.stamp);
            return (all, $"NAS dự phòng (bản sao lưu {newest})");
        }

        private static void Sort(List<TaskItem> list) =>
            list.Sort((a, b) => a.Year != b.Year ? b.Year.CompareTo(a.Year) : b.Id.CompareTo(a.Id));
    }
}
