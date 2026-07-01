using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Helpers;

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
        private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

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

        public void SetLeaderElectionService(LeaderElectionService service)
        {
            // Will update tracking to use this service
        }

        public void InvalidateCache()
        {
            _tasksCache = null;
            _cacheTimestamp = DateTime.MinValue;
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

            if (_tasksCache != null && DateTime.Now - _cacheTimestamp < CacheDuration)
            {
                return _tasksCache;
            }

            _tasksCache = LoadTasksFromSQLite();
            _cacheTimestamp = DateTime.Now;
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
                return false;
            }
        }

        private List<TaskItem> LoadTasksFromSQLite()
        {
            var allTasks = new List<TaskItem>();
            try
            {
                string? oneDriveRoot = GetOneDriveRootPath();
                if (string.IsNullOrEmpty(oneDriveRoot) || !Directory.Exists(oneDriveRoot))
                {
                    System.Diagnostics.Debug.WriteLine("[Sqlite Mode] Không tìm thấy đường dẫn OneDrive cục bộ hợp lệ để load SQLite.");
                    return LoadTasksFromLocalJson(); // Fallback sang JSON nếu mất đường dẫn
                }

                // Quét qua các năm
                foreach (int year in GetAvailableYears())
                {
                    string dbPath = Path.Combine(oneDriveRoot, $"Năm {year}", "TaskApp", "tasks.db");
                    string jsonPath = Path.Combine(oneDriveRoot, $"Năm {year}", "TaskApp", "tasks.json");

                    // Tự động di trú dữ liệu cũ nếu SQLite chưa có
                    if (!File.Exists(dbPath) || new FileInfo(dbPath).Length == 0)
                    {
                        if (File.Exists(jsonPath))
                        {
                            var jsonTasks = new List<TaskItem>();
                            LoadTasksFromFile(jsonPath, year, jsonTasks); // Gọi hàm đọc tự kích hoạt BulkSave sang SQLite
                        }
                    }

                    if (File.Exists(dbPath))
                    {
                        var sqliteTasks = SqliteDbHelper.LoadTasks(dbPath);
                        foreach (var t in sqliteTasks)
                        {
                            if (t.Year == 0) t.Year = year;
                            if (!allTasks.Any(existing => existing.Id == t.Id && existing.Year == t.Year))
                            {
                                allTasks.Add(t);
                            }
                        }
                    }
                }

                // Sắp xếp danh sách giống cơ chế cũ (Năm giảm dần, ID giảm dần)
                allTasks.Sort((a, b) =>
                {
                    int yearCompare = b.Year.CompareTo(a.Year);
                    if (yearCompare != 0) return yearCompare;
                    return b.Id.CompareTo(a.Id);
                });

                System.Diagnostics.Debug.WriteLine($"[Sqlite Mode] Đã nạp thành công {allTasks.Count} hồ sơ từ SQLite cục bộ.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Sqlite Mode] Lỗi load SQLite, tự động fallback sang JSON: {ex.Message}");
                return LoadTasksFromLocalJson();
            }

            return allTasks;
        }

        /// <summary>
        /// Đọc trực tiếp các file tasks.json và tasks_legacy.json cục bộ và merge dữ liệu hiển thị
        /// </summary>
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

                // Quét qua các năm
                foreach (int year in GetAvailableYears())
                {
                    // 1. Quét file tasks.json (công việc hiện hành)
                    string jsonPath = Path.Combine(oneDriveRoot, $"Năm {year}", "TaskApp", "tasks.json");
                    LoadTasksFromFile(jsonPath, year, allTasks);

                    // 2. Quét file tasks_legacy.json (công việc lịch sử)
                    string legacyJsonPath = Path.Combine(oneDriveRoot, $"Năm {year}", "TaskApp", "tasks_legacy.json");
                    LoadTasksFromFile(legacyJsonPath, year, allTasks);
                }

                // Sắp xếp danh sách giống cơ chế cũ (Năm giảm dần, ID giảm dần)
                allTasks.Sort((a, b) =>
                {
                    int yearCompare = b.Year.CompareTo(a.Year);
                    if (yearCompare != 0) return yearCompare;
                    return b.Id.CompareTo(a.Id);
                });

                System.Diagnostics.Debug.WriteLine($"[Offline Mode] Đã nạp thành công {allTasks.Count} hồ sơ từ JSON cục bộ.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Offline Mode] Lỗi tổng thể khi load JSON: {ex.Message}");
            }

            return allTasks;
        }

        /// <summary>
        /// Đọc và giải tuần tự dữ liệu từ một file JSON cụ thể, xử lý ép kiểu số an toàn
        /// </summary>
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
                            // Đảm bảo không nạp trùng ID và Year
                            if (!allTasks.Any(existing => existing.Id == t.Id && existing.Year == t.Year))
                            {
                                allTasks.Add(t);
                            }
                        }

                        // TỰ ĐỘNG DI TRÚ SANG SQLITE (Giai đoạn chạy song song)
                        try
                        {
                            string dbPath = Path.Combine(Path.GetDirectoryName(jsonPath) ?? string.Empty, "tasks.db");
                            if (!File.Exists(dbPath) || new FileInfo(dbPath).Length == 0)
                            {
                                System.Diagnostics.Debug.WriteLine($"[Sqlite Migration] Đang tự động di trú {tasks.Count} hồ sơ năm {year} sang SQLite: {dbPath}");
                                SqliteDbHelper.BulkSaveTasks(dbPath, tasks);
                            }
                        }
                        catch (Exception migrationEx)
                        {
                            System.Diagnostics.Debug.WriteLine($"[Sqlite Migration] Lỗi di trú tự động: {migrationEx.Message}");
                        }
                    }
                }
                catch (Exception fileEx)
                {
                    System.Diagnostics.Debug.WriteLine($"[Offline Mode] Lỗi đọc file JSON {jsonPath}: {fileEx.Message}");
                }
            }
        }

        /// <summary>
        /// Lưu trữ danh sách tasks thuộc về một năm cụ thể xuống file tasks.json tương ứng
        /// </summary>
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

                // Lọc chỉ lưu các task thuộc năm chỉ định và không phải dữ liệu lịch sử (legacy)
                // Lưu ý: tệp tasks.json chỉ chứa dữ liệu active, tasks_legacy.json là file tĩnh không ghi đè
                var tasksOfYear = allTasks.Where(t => t.Year == year).ToList();

                // Loại bỏ bớt các task trùng khớp từ file legacy (nếu có nạp chung trong bộ nhớ)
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
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping // Tiếng Việt có dấu chuẩn Json không bị escape
                };
                string jsonString = JsonSerializer.Serialize(tasksOfYear, options);
                await File.WriteAllTextAsync(jsonPath, jsonString, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

                // GHI KÉP SONG SONG SANG SQLITE (Dual Write - Bước 1)
                try
                {
                    string dbPath = Path.Combine(taskAppDir, "tasks.db");
                    SqliteDbHelper.BulkSaveTasks(dbPath, tasksOfYear);
                    System.Diagnostics.Debug.WriteLine($"[Sqlite Sync] Ghi kép thành công {tasksOfYear.Count} hồ sơ năm {year} sang SQLite.");
                }
                catch (Exception sqlEx)
                {
                    System.Diagnostics.Debug.WriteLine($"[Sqlite Sync] Lỗi ghi kép SQLite: {sqlEx.Message}");
                }

                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi ghi file JSON cho năm {year}: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Lấy thư mục gốc OneDrive của User từ Settings hoặc ConfigLoader
        /// </summary>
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
        // Cloud operations (đã bỏ — app chỉ dùng local, OneDrive tự sync)
        // ──────────────────────────────────────────────

        // ──────────────────────────────────────────────
        // Folder operations (physical OneDrive folders)
        // ──────────────────────────────────────────────

        /// <summary>
        /// Tạo thư mục vật lý cho task mới. Trả về đường dẫn đầy đủ.
        /// customRoot: đường dẫn đầy đủ (đã bao gồm Năm {year} và private name) — dùng cho private task.
        /// </summary>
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

        /// <summary>
        /// Quét tên folder local để tìm ID lớn nhất hiện có.
        /// </summary>
        public int GetMaxPhysicalIdAsync(int year)
        {
            return GetMaxPhysicalIdLocal(year);
        }

        /// <summary>
        /// Fallback: quét tên folder local để tìm ID lớn nhất.
        /// </summary>
        private int GetMaxPhysicalIdLocal(int year)
        {
            string? root = GetOneDriveRootPath();
            if (string.IsNullOrEmpty(root)) return 0;

            string basePath = Path.Combine(root, $"Năm {year}");
            if (!Directory.Exists(basePath)) return 0;

            int maxId = 0;
            foreach (string dir in Directory.GetDirectories(basePath))
            {
                string name = Path.GetFileName(dir);
                var match = Regex.Match(name, @"Thẩm định (\d+)");
                if (match.Success)
                {
                    int id = int.Parse(match.Groups[1].Value);
                    if (id > maxId) maxId = id;
                }
            }
            return maxId;
        }

        /// <summary>
        /// Tìm folder _đã xóa trống và khôi phục để tái sử dụng.
        /// Trả về tên folder (không có đường dẫn), hoặc "" nếu không có.
        /// </summary>
        public string ClaimDeletedFolder(int year)
        {
            string? root = GetOneDriveRootPath();
            if (string.IsNullOrEmpty(root)) return string.Empty;

            string basePath = Path.Combine(root, $"Năm {year}");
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

        /// <summary>
        /// Đổi tên thư mục thành {name}_đã xóa (xóa mềm). Hỗ trợ cả public và private task.
        /// </summary>
        public bool MarkFolderDeleted(TaskItem task)
        {
            System.Diagnostics.Debug.WriteLine($"[ApiService] MarkFolderDeleted: task.Id={task.Id}, Folder='{task.Folder}', IsPrivate={task.IsPrivate}, TargetUser='{task.TargetUser}'");

            string? root = GetOneDriveRootPath();
            System.Diagnostics.Debug.WriteLine($"[ApiService] MarkFolderDeleted: root='{root}'");
            if (string.IsNullOrEmpty(root))
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] MarkFolderDeleted FAIL: root null/empty");
                return false;
            }

            string oldPath;
            if (task.IsPrivate && !string.IsNullOrEmpty(task.TargetUser))
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                string? privateRoot = userSettings.PrivateRootPath;
                string? privateName = ConfigLoader.GetPrivateNameForUser(task.TargetUser);
                System.Diagnostics.Debug.WriteLine($"[ApiService] MarkFolderDeleted private: privateRoot='{privateRoot}', privateName='{privateName}'");
                if (string.IsNullOrEmpty(privateRoot) || string.IsNullOrEmpty(privateName))
                {
                    System.Diagnostics.Debug.WriteLine($"[ApiService] MarkFolderDeleted FAIL: privateRoot or privateName empty");
                    return false;
                }
                oldPath = Path.Combine(privateRoot, $"Năm {task.Year}", privateName, task.Folder);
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
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi đánh dấu xóa folder {oldPath}: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Xóa vĩnh viễn thư mục. Hỗ trợ cả public và private task.
        /// </summary>
        public bool DeleteFolderPermanently(TaskItem task)
        {
            System.Diagnostics.Debug.WriteLine($"[ApiService] DeleteFolderPermanently: task.Id={task.Id}, Folder='{task.Folder}', IsPrivate={task.IsPrivate}, TargetUser='{task.TargetUser}'");

            string? root = GetOneDriveRootPath();
            if (string.IsNullOrEmpty(root))
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] DeleteFolderPermanently FAIL: root null/empty");
                return false;
            }

            string oldPath;
            if (task.IsPrivate && !string.IsNullOrEmpty(task.TargetUser))
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                string? privateRoot = userSettings.PrivateRootPath;
                string? privateName = ConfigLoader.GetPrivateNameForUser(task.TargetUser);
                if (string.IsNullOrEmpty(privateRoot) || string.IsNullOrEmpty(privateName))
                {
                    System.Diagnostics.Debug.WriteLine($"[ApiService] DeleteFolderPermanently FAIL: privateRoot or privateName empty");
                    return false;
                }
                oldPath = Path.Combine(privateRoot, $"Năm {task.Year}", privateName, task.Folder);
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
                Directory.Delete(oldPath, true);
                System.Diagnostics.Debug.WriteLine($"[ApiService] Đã xóa vĩnh viễn folder: {oldPath}");
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi xóa vĩnh viễn folder {oldPath}: {ex.Message}");
                return false;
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
}