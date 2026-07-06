using System;
using System.Text.Json.Serialization;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public enum ApiMode { Standalone, Host, Client }

    public class ApiService
    {
        private readonly HttpClient _httpClient;
        private readonly LeaderElectionService? _leaderElection;

        private ApiMode _mode = ApiMode.Standalone;
        private string _hostBaseUrl = "";

        private List<TaskItem>? _tasksCache;
        private DateTime _cacheTimestamp = DateTime.MinValue;
        private readonly Dictionary<int, DateTime> _lastCacheFileMtimes = new();
        private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);
        private readonly Dictionary<int, int> _maxIdCache = new(); // year → maxId

        public ApiService(LeaderElectionService? leaderElection = null)
        {
            _httpClient = new HttpClient();
            _httpClient.DefaultRequestHeaders.Add("X-User-Name", ConfigLoader.CurrentUser);
            _leaderElection = leaderElection;
        }

        public void SetMode(ApiMode mode, string hostBaseUrl = "")
        {
            _mode = mode;
            _hostBaseUrl = hostBaseUrl;
            InvalidateCache();
        }

        public ApiMode CurrentMode => _mode;
        public string HostBaseUrl => _hostBaseUrl;

        public string? LastFolderError { get; set; }

        public void ClearFolderError()
        {
            LastFolderError = null;
        }

        public void SetLeaderElectionService(LeaderElectionService service)
        {
        }

        public void InvalidateCache()
        {
            _tasksCache = null;
            _cacheTimestamp = DateTime.MinValue;
            _lastCacheFileMtimes.Clear();
        }

        public int[] GetAvailableYears()
        {
            string? root = GetOneDriveRootPath();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                return Array.Empty<int>();

            var years = new List<int>();
            foreach (string dir in Directory.GetDirectories(root))
            {
                string name = Path.GetFileName(dir);
                var match = Regex.Match(name, @"^Năm (\d{4})$");
                if (match.Success && int.TryParse(match.Groups[1].Value, out int year))
                    years.Add(year);
            }
            return years.OrderByDescending(y => y).ToArray();
        }

        public async Task<List<TaskItem>> GetTasksAsync()
        {
            if (_mode == ApiMode.Client && !string.IsNullOrEmpty(_hostBaseUrl))
            {
                return await GetTasksViaHttpAsync();
            }

            string? oneDriveRoot = GetOneDriveRootPath();
            bool anyChanged = false;
            if (!string.IsNullOrEmpty(oneDriveRoot))
            {
                foreach (int y in GetAvailableYears())
                {
                    string path = Path.Combine(oneDriveRoot, $"Năm {y}", "TaskApp", "tasks.json");
                    if (File.Exists(path))
                    {
                        try
                        {
                            var currentMtime = File.GetLastWriteTimeUtc(path);
                            if (!_lastCacheFileMtimes.TryGetValue(y, out var lastMtime) || currentMtime != lastMtime)
                            {
                                _lastCacheFileMtimes[y] = currentMtime;
                                anyChanged = true;
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi đọc mtime cache cho năm {y}: {ex.Message}");
                        }
                    }
                }
            }

            if (_tasksCache != null && !anyChanged)
            {
                return _tasksCache;
            }

            _tasksCache = LoadTasksFromLocalJson();
            return _tasksCache;
        }

        private async Task<List<TaskItem>> GetTasksViaHttpAsync()
        {
            try
            {
                string url = $"{_hostBaseUrl}/api/tasks";
                var tasks = await _httpClient.GetFromJsonAsync<List<TaskItem>>(url);
                TrackClient();
                return tasks ?? [];
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi gọi API host: {ex.Message}");
                if (_leaderElection != null) await _leaderElection.ReconcileNowAsync();
                return [];
            }
        }

        private void TrackClient()
        {
            if (_leaderElection != null)
            {
                string ip = ConfigLoader.GetMyIp();
                _leaderElection.RecordClientActivity(ConfigLoader.CurrentUser, ip);
            }
        }

        public async Task<bool> CreateTaskAsync(TaskItem task)
        {
            if (_mode == ApiMode.Client && !string.IsNullOrEmpty(_hostBaseUrl))
            {
                return await CreateTaskViaHttpAsync(task);
            }

            try
            {
                string? oneDriveRoot = GetOneDriveRootPath();
                if (string.IsNullOrEmpty(oneDriveRoot)) return false;

                var activeTasks = new List<TaskItem>();
                foreach (int y in GetAvailableYears())
                {
                    string jsonPath = Path.Combine(oneDriveRoot, $"Năm {y}", "TaskApp", "tasks.json");
                    LoadTasksFromFile(jsonPath, y, activeTasks);
                }

                activeTasks.Add(task);
                bool success = await SaveTasksOfYearAsync(task.Year, activeTasks);
                return success;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi tạo Task cục bộ: {ex.Message}");
                return false;
            }
        }

        private async Task<bool> CreateTaskViaHttpAsync(TaskItem task)
        {
            try
            {
                string url = $"{_hostBaseUrl}/api/tasks";
                var response = await _httpClient.PostAsJsonAsync(url, task);
                TrackClient();
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi gọi API tạo task: {ex.Message}");
                if (_leaderElection != null) await _leaderElection.ReconcileNowAsync();
                return false;
            }
        }

        public async Task<bool> UpdateTaskAsync(TaskItem task)
        {
            if (_mode == ApiMode.Client && !string.IsNullOrEmpty(_hostBaseUrl))
            {
                return await UpdateTaskViaHttpAsync(task);
            }

            try
            {
                string? oneDriveRoot = GetOneDriveRootPath();
                if (string.IsNullOrEmpty(oneDriveRoot)) return false;

                var activeTasks = new List<TaskItem>();
                foreach (int y in GetAvailableYears())
                {
                    string jsonPath = Path.Combine(oneDriveRoot, $"Năm {y}", "TaskApp", "tasks.json");
                    LoadTasksFromFile(jsonPath, y, activeTasks);
                }

                var match = activeTasks.FirstOrDefault(t => t.Id == task.Id && t.Year == task.Year);
                if (match != null)
                {
                    match.Title = task.Title;
                    match.Category = task.Category;
                    match.Folder = task.Folder;
                    match.Status = task.Status;
                    match.GroupId = task.GroupId;
                    match.StartDate = task.StartDate;
                    match.DueDate = task.DueDate;
                    match.Deadline = task.Deadline;
                    match.PendingReason = task.PendingReason;
                    match.Content = task.Content;
                    match.IsPrivate = task.IsPrivate;
                    match.SharedWith = task.SharedWith;
                    match.History = task.History;
                    match.FinalReport = task.FinalReport;
                    match.Author = task.Author;
                    match.TargetUser = task.TargetUser;
                    match.CreatedAt = task.CreatedAt;
                    match.EditedAt = task.EditedAt;

                    bool success = await SaveTasksOfYearAsync(task.Year, activeTasks);
                    return success;
                }
                return false;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi cập nhật Task cục bộ: {ex.Message}");
                return false;
            }
        }

        private async Task<bool> UpdateTaskViaHttpAsync(TaskItem task)
        {
            try
            {
                string url = $"{_hostBaseUrl}/api/tasks/{task.Id}/{task.Year}";
                var response = await _httpClient.PutAsJsonAsync(url, task);
                TrackClient();
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi gọi API cập nhật task: {ex.Message}");
                if (_leaderElection != null) await _leaderElection.ReconcileNowAsync();
                return false;
            }
        }

        public async Task<bool> DeleteTaskAsync(TaskItem task)
        {
            if (_mode == ApiMode.Client && !string.IsNullOrEmpty(_hostBaseUrl))
            {
                return await DeleteTaskViaHttpAsync(task);
            }

            try
            {
                string? oneDriveRoot = GetOneDriveRootPath();
                if (string.IsNullOrEmpty(oneDriveRoot)) return false;

                var activeTasks = new List<TaskItem>();
                foreach (int y in GetAvailableYears())
                {
                    string jsonPath = Path.Combine(oneDriveRoot, $"Năm {y}", "TaskApp", "tasks.json");
                    LoadTasksFromFile(jsonPath, y, activeTasks);
                }

                var match = activeTasks.FirstOrDefault(t => t.Id == task.Id && t.Year == task.Year);
                if (match != null)
                {
                    activeTasks.Remove(match);
                    bool success = await SaveTasksOfYearAsync(task.Year, activeTasks);
                    return success;
                }
                return false;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi xóa Task cục bộ: {ex.Message}");
                return false;
            }
        }

        private async Task<bool> DeleteTaskViaHttpAsync(TaskItem task)
        {
            try
            {
                string url = $"{_hostBaseUrl}/api/tasks/{task.Id}/{task.Year}";
                var response = await _httpClient.DeleteAsync(url);
                TrackClient();
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi gọi API xóa task: {ex.Message}");
                if (_leaderElection != null) await _leaderElection.ReconcileNowAsync();
                return false;
            }
        }

        public async Task<TaskChangeResult> CheckTaskChangeAsync(double mtime)
        {
            if (_mode != ApiMode.Client || string.IsNullOrEmpty(_hostBaseUrl))
            {
                return new TaskChangeResult { Changed = false, Mtime = mtime };
            }

            try
            {
                string url = $"{_hostBaseUrl}/api/tasks/wait_change?mtime={mtime.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
                var result = await _httpClient.GetFromJsonAsync<TaskChangeResult>(url);
                return result ?? new TaskChangeResult { Changed = false, Mtime = mtime };
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi kiểm tra thay đổi task: {ex.Message}");
                return new TaskChangeResult { Changed = false, Mtime = mtime };
            }
        }

        private List<TaskItem> LoadTasksFromLocalJson()
        {
            var allTasks = new List<TaskItem>();
            try
            {
                string? oneDriveRoot = GetOneDriveRootPath();
                if (string.IsNullOrEmpty(oneDriveRoot) || !Directory.Exists(oneDriveRoot))
                {
                    System.Diagnostics.Debug.WriteLine("[Offline Mode] Không tìm thấy đường dẫn OneDrive cục bộ hợp lệ để load JSON.");
                    return [];
                }

                foreach (int year in GetAvailableYears())
                {
                    string jsonPath = Path.Combine(oneDriveRoot, $"Năm {year}", "TaskApp", "tasks.json");
                    LoadTasksFromFile(jsonPath, year, allTasks);

                    string legacyJsonPath = Path.Combine(oneDriveRoot, $"Năm {year}", "TaskApp", "tasks_legacy.json");
                    LoadTasksFromFile(legacyJsonPath, year, allTasks);
                }

                allTasks.Sort((a, b) =>
                {
                    int yearCompare = b.Year.CompareTo(a.Year);
                    if (yearCompare != 0) return yearCompare;
                    return b.Id.CompareTo(a.Id);
                });

                foreach (var t in allTasks)
                {
                    int max = _maxIdCache.GetValueOrDefault(t.Year, 0);
                    if (t.Id > max)
                        _maxIdCache[t.Year] = t.Id;
                }

                System.Diagnostics.Debug.WriteLine($"[Offline Mode] Đã nạp {allTasks.Count} hồ sơ từ JSON.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Offline Mode] Lỗi tổng thể khi load JSON: {ex.Message}");
            }

            return allTasks;
        }

        private void LoadTasksFromFile(string jsonPath, int year, List<TaskItem> allTasks)
        {
            if (File.Exists(jsonPath))
            {
                try
                {
                    System.Diagnostics.Debug.WriteLine($"[Offline Mode] Đang tải file JSON: {jsonPath}");
                    string jsonString = File.ReadAllText(jsonPath);

                    var options = new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true,
                        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString
                    };
                    var tasks = JsonSerializer.Deserialize<List<TaskItem>>(jsonString, options);

                    if (tasks != null)
                    {
                        foreach (var t in tasks)
                        {
                            if (t.Year == 0) t.Year = year;
                            if (!allTasks.Any(existing => existing.Id == t.Id && existing.Year == t.Year))
                            {
                                allTasks.Add(t);
                            }
                        }
                    }
                }
                catch (Exception fileEx)
                {
                    System.Diagnostics.Debug.WriteLine($"[Offline Mode] Lỗi đọc file JSON {jsonPath}: {fileEx.Message}");
                }
            }
        }

        private async Task<bool> SaveTasksOfYearAsync(int year, List<TaskItem> allTasks)
        {
            try
            {
                string? oneDriveRoot = GetOneDriveRootPath();
                if (string.IsNullOrEmpty(oneDriveRoot) || !Directory.Exists(oneDriveRoot))
                {
                    return false;
                }

                string taskAppDir = Path.Combine(oneDriveRoot, $"Năm {year}", "TaskApp");
                if (!Directory.Exists(taskAppDir))
                {
                    Directory.CreateDirectory(taskAppDir);
                }

                string jsonPath = Path.Combine(taskAppDir, "tasks.json");

                var tasksOfYear = allTasks.Where(t => t.Year == year).ToList();

                string legacyJsonPath = Path.Combine(oneDriveRoot, $"Năm {year}", "TaskApp", "tasks_legacy.json");
                if (File.Exists(legacyJsonPath))
                {
                    var legacyTasks = new List<TaskItem>();
                    LoadTasksFromFile(legacyJsonPath, year, legacyTasks);
                    tasksOfYear = tasksOfYear.Where(t => !legacyTasks.Any(l => l.Id == t.Id && l.Year == t.Year)).ToList();
                }

                var options = new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                };
                string jsonString = JsonSerializer.Serialize(tasksOfYear, options);
                await File.WriteAllTextAsync(jsonPath, jsonString, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi ghi file JSON cho năm {year}: {ex.Message}");
                return false;
            }
        }

        private string? GetOneDriveRootPath()
        {
            string? oneDriveRoot = null;
            try
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                if (!string.IsNullOrEmpty(userSettings.LocalRootPath) && Directory.Exists(userSettings.LocalRootPath))
                {
                    oneDriveRoot = userSettings.LocalRootPath;
                }
            }
            catch { }

            if (string.IsNullOrEmpty(oneDriveRoot))
            {
                oneDriveRoot = ConfigLoader.GetPathForCurrentUser();
            }
            return oneDriveRoot;
        }

        // ──────────────────────────────────────────────
        // Folder operations (physical OneDrive folders)
        // ──────────────────────────────────────────────

        public string CreateTaskFolder(string folderName, int year, string? customRoot = null)
        {
            string? root = customRoot ?? GetOneDriveRootPath();
            if (string.IsNullOrEmpty(root)) return string.Empty;

            string path = customRoot != null
                ? Path.Combine(customRoot, folderName)
                : Path.Combine(root, $"Năm {year}", folderName);
            Directory.CreateDirectory(path);
            System.Diagnostics.Debug.WriteLine($"[ApiService] Đã tạo thư mục: {path}");
            return path;
        }

        public string? GetRootPath() => GetOneDriveRootPath();

        public int GetNextTaskId(int year)
        {
            if (!_maxIdCache.TryGetValue(year, out int currentMax))
            {
                currentMax = ScanFoldersForMaxId(year);
                _maxIdCache[year] = currentMax;
            }
            int nextId = currentMax + 1;
            _maxIdCache[year] = nextId;
            return nextId;
        }

        private int ScanFoldersForMaxId(int year)
        {
            string? root = GetOneDriveRootPath();
            if (string.IsNullOrEmpty(root)) return 0;

            int maxId = 0;
            string basePath = Path.Combine(root, $"Năm {year}");
            if (Directory.Exists(basePath))
            {
                foreach (string dir in Directory.GetDirectories(basePath))
                {
                    string name = Path.GetFileName(dir);
                    var match = Regex.Match(name, @"Thẩm định (\d+)");
                    if (match.Success && int.TryParse(match.Groups[1].Value, out int id) && id > maxId)
                        maxId = id;
                }
            }

            var (_, userSettings) = SettingsService.LoadSettings();
            string? privateRoot = userSettings.PrivateRootPath;
            if (!string.IsNullOrEmpty(privateRoot))
            {
                if (ConfigLoader.IsPrivateRootOwner())
                {
                    foreach (string? privateName in ConfigLoader.AllPrivateNames)
                    {
                        string userYearPath = Path.Combine(privateRoot, privateName, $"Năm {year}");
                        if (Directory.Exists(userYearPath))
                        {
                            foreach (string dir in Directory.GetDirectories(userYearPath))
                            {
                                var m = Regex.Match(Path.GetFileName(dir), @"Thẩm định (\d+)");
                                if (m.Success && int.TryParse(m.Groups[1].Value, out int id) && id > maxId)
                                    maxId = id;
                            }
                        }
                    }
                }
                else
                {
                    string privateYearPath = Path.Combine(privateRoot, $"Năm {year}");
                    if (Directory.Exists(privateYearPath))
                    {
                        foreach (string dir in Directory.GetDirectories(privateYearPath))
                        {
                            var m = Regex.Match(Path.GetFileName(dir), @"Thẩm định (\d+)");
                            if (m.Success && int.TryParse(m.Groups[1].Value, out int id) && id > maxId)
                                maxId = id;
                        }
                    }
                }
            }

            return maxId;
        }

        public string ClaimDeletedFolder(int year, string? customRoot = null)
        {
            string? root = customRoot ?? GetOneDriveRootPath();
            if (string.IsNullOrEmpty(root)) return string.Empty;

            string basePath = customRoot != null ? customRoot : Path.Combine(root, $"Năm {year}");
            if (!Directory.Exists(basePath)) return string.Empty;

            foreach (string dir in Directory.GetDirectories(basePath))
            {
                string name = Path.GetFileName(dir);
                if (!name.EndsWith("_đã xóa", StringComparison.OrdinalIgnoreCase)) continue;

                if (!IsFolderReallyEmpty(dir)) continue;

                string cleanName = name.Replace("_đã xóa", "");
                try
                {
                    Directory.Move(dir, Path.Combine(basePath, cleanName));
                    System.Diagnostics.Debug.WriteLine($"[ApiService] Đã khôi phục folder '{name}' -> '{cleanName}'");
                    return cleanName;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi khôi phục folder '{name}': {ex.Message}");
                }
            }
            return string.Empty;
        }

        public bool MarkFolderDeleted(TaskItem task)
        {
            System.Diagnostics.Debug.WriteLine($"[ApiService] MarkFolderDeleted: task.Id={task.Id}, Folder='{task.Folder}', IsPrivate={task.IsPrivate}, TargetUser='{task.TargetUser}'");

            string? root = GetOneDriveRootPath();
            System.Diagnostics.Debug.WriteLine($"[ApiService] MarkFolderDeleted: root='{root}'");
            if (string.IsNullOrEmpty(root))
            {
                LastFolderError = "Đường dẫn OneDrive cục bộ trống hoặc chưa được cấu hình.";
                System.Diagnostics.Debug.WriteLine($"[ApiService] MarkFolderDeleted FAIL: root null/empty");
                return false;
            }

            string oldPath;
            if (task.IsPrivate && !string.IsNullOrEmpty(task.TargetUser))
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                string? privateRoot = userSettings.PrivateRootPath;
                if (string.IsNullOrEmpty(privateRoot))
                {
                    LastFolderError = "Không tìm thấy cấu hình thư mục Private cho hồ sơ mật.";
                    System.Diagnostics.Debug.WriteLine($"[ApiService] MarkFolderDeleted FAIL: privateRoot empty");
                    return false;
                }
                oldPath = ConfigLoader.BuildPrivateTaskPath(privateRoot, task.Year, task.Folder, task.TargetUser)
                          ?? Path.Combine(privateRoot, $"Năm {task.Year}", task.Folder);
            }
            else
            {
                oldPath = Path.Combine(root, $"Năm {task.Year}", task.Folder);
            }

            string deletedPath = oldPath + "_đã xóa";
            System.Diagnostics.Debug.WriteLine($"[ApiService] MarkFolderDeleted: oldPath='{oldPath}'");
            System.Diagnostics.Debug.WriteLine($"[ApiService] MarkFolderDeleted: Directory.Exists(oldPath)={Directory.Exists(oldPath)}, Directory.Exists(deletedPath)={Directory.Exists(deletedPath)}");

            if (Directory.Exists(deletedPath))
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] MarkFolderDeleted: already deleted at {deletedPath}");
                return true;
            }
            if (!Directory.Exists(oldPath))
            {
                LastFolderError = $"Không tìm thấy thư mục của hồ sơ trên ổ đĩa: {oldPath}";
                System.Diagnostics.Debug.WriteLine($"[ApiService] MarkFolderDeleted FAIL: oldPath NOT FOUND on disk");
                return false;
            }

            try
            {
                Directory.Move(oldPath, deletedPath);
                System.Diagnostics.Debug.WriteLine($"[ApiService] Đã đánh dấu xóa folder: {oldPath} -> {deletedPath}");
                return true;
            }
            catch (Exception ex)
            {
                LastFolderError = ex.Message;
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi đánh dấu xóa folder {oldPath}: {ex.Message}");
                return false;
            }
        }

        public bool DeleteFolderPermanently(TaskItem task)
        {
            System.Diagnostics.Debug.WriteLine($"[ApiService] DeleteFolderPermanently: task.Id={task.Id}, Folder='{task.Folder}', IsPrivate={task.IsPrivate}, TargetUser='{task.TargetUser}'");

            string? root = GetOneDriveRootPath();
            if (string.IsNullOrEmpty(root))
            {
                LastFolderError = "Đường dẫn OneDrive cục bộ trống hoặc chưa được cấu hình.";
                System.Diagnostics.Debug.WriteLine($"[ApiService] DeleteFolderPermanently FAIL: root null/empty");
                return false;
            }

            string oldPath;
            if (task.IsPrivate && !string.IsNullOrEmpty(task.TargetUser))
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                string? privateRoot = userSettings.PrivateRootPath;
                if (string.IsNullOrEmpty(privateRoot))
                {
                    LastFolderError = "Không tìm thấy cấu hình thư mục Private cho hồ sơ mật.";
                    System.Diagnostics.Debug.WriteLine($"[ApiService] DeleteFolderPermanently FAIL: privateRoot empty");
                    return false;
                }
                oldPath = ConfigLoader.BuildPrivateTaskPath(privateRoot, task.Year, task.Folder, task.TargetUser)
                          ?? Path.Combine(privateRoot, $"Năm {task.Year}", task.Folder);
            }
            else
            {
                oldPath = Path.Combine(root, $"Năm {task.Year}", task.Folder);
            }

            System.Diagnostics.Debug.WriteLine($"[ApiService] DeleteFolderPermanently: path='{oldPath}'");

            if (!Directory.Exists(oldPath))
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] DeleteFolderPermanently: Directory NOT FOUND on disk");
                return true;
            }

            try
            {
                DeleteDirectoryRobust(oldPath);
                System.Diagnostics.Debug.WriteLine($"[ApiService] Đã xóa vĩnh viễn folder: {oldPath}");
                return true;
            }
            catch (Exception ex)
            {
                LastFolderError = ex.Message;
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi xóa vĩnh viễn folder {oldPath}: {ex.Message}");
                return false;
            }
        }

        private static void DeleteDirectoryRobust(string targetDir)
        {
            if (!Directory.Exists(targetDir)) return;

            string[] files = Directory.GetFiles(targetDir);
            string[] dirs = Directory.GetDirectories(targetDir);

            foreach (string file in files)
            {
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
            }

            foreach (string dir in dirs)
            {
                DeleteDirectoryRobust(dir);
            }

            File.SetAttributes(targetDir, FileAttributes.Normal);

            int retries = 3;
            while (retries > 0)
            {
                try
                {
                    Directory.Delete(targetDir, false);
                    return;
                }
                catch (IOException)
                {
                    retries--;
                    if (retries == 0) throw;
                    System.Threading.Thread.Sleep(100);
                }
            }
        }

        private static bool IsFolderReallyEmpty(string folderPath)
        {
            if (!Directory.Exists(folderPath)) return true;
            var files = Directory.GetFiles(folderPath)
                .Select(Path.GetFileName)
                .Where(f => f != ".DS_Store" && f != "Thumbs.db" && f != "desktop.ini");
            var dirs = Directory.GetDirectories(folderPath).Select(Path.GetFileName);
            return !files.Any() && !dirs.Any();
        }
    }

    public class TaskChangeResult
    {
        [JsonPropertyName("changed")]
        public bool Changed { get; set; }

        [JsonPropertyName("mtime")]
        public double Mtime { get; set; }
    }
}
