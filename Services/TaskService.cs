using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Models;
using System.Diagnostics;
namespace TaskApp_WinUI3.Services
{
    public class TaskService
    {
        private readonly ApiService _apiService;

        public ApiService ApiService => _apiService;
        public string CurrentUser { get; }
        public int CurrentYear { get; set; }

        private static readonly HashSet<string> DefaultAdminUsers = new(StringComparer.OrdinalIgnoreCase)
        {
            "hoangbh", "vt4"
        };

        private static readonly string ConfigPath = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory, "shared_folder_config.json");

        public TaskService(ApiService apiService, string currentUser, int currentYear)
        {
            _apiService = apiService;
            CurrentUser = currentUser;
            CurrentYear = currentYear;
        }

        // ──────────────────────────────────────────────
        // Cấu hình
        // ──────────────────────────────────────────────

        public Dictionary<string, object> LoadSharedFolderConfig()
        {
            if (!File.Exists(ConfigPath))
                return [];

            try
            {
                string json = File.ReadAllText(ConfigPath);
                return JsonSerializer.Deserialize<Dictionary<string, object>>(json) ?? [];
            }
            catch
            {
                return [];
            }
        }

        // ──────────────────────────────────────────────
        // Quyền
        // ──────────────────────────────────────────────

        private bool? _isAdmin;

        public bool IsAdmin
        {
            get
            {
                if (_isAdmin.HasValue)
                    return _isAdmin.Value;

                var config = LoadSharedFolderConfig();
                if (config.TryGetValue("admin_users", out var adminListObj) &&
                    adminListObj is JsonElement adminListEl &&
                    adminListEl.ValueKind == JsonValueKind.Array)
                {
                    var adminList = JsonSerializer.Deserialize<List<string>>(adminListEl.GetRawText());
                    if (adminList != null && adminList.Count > 0)
                    {
                        _isAdmin = adminList.Any(a => string.Equals(a, CurrentUser, StringComparison.OrdinalIgnoreCase));
                        return _isAdmin.Value;
                    }
                }
                _isAdmin = DefaultAdminUsers.Contains(CurrentUser);
                return _isAdmin.Value;
            }
        }

        public bool ElevateToAdmin(string password)
        {
            string correctPassword = "evn@123";
            if (password == correctPassword)
            {
                _isAdmin = true;
                return true;
            }
            return false;
        }

        public bool CanModify(TaskItem task)
        {
            if (task.Status == "done")
                return IsAdmin;
            return IsAdmin ||
                   string.Equals(task.Author, CurrentUser, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(task.Author, ConfigLoader.GetFolderSuffix(CurrentUser), StringComparison.OrdinalIgnoreCase);
        }

        public bool CanAccessFolder(TaskItem task)
        {
            if (task.Status == "done")
                return IsAdmin;
            return IsAdmin ||
                   string.Equals(task.Author, CurrentUser, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(task.Author, ConfigLoader.GetFolderSuffix(CurrentUser), StringComparison.OrdinalIgnoreCase);
        }

        public bool CanManagePermissions(TaskItem task)
        {
            Debug.WriteLine($"[DEBUG] Kiểm tra quyền: User='{CurrentUser}', Author='{task.Author}', Private={task.IsPrivate}");

            // 1. Nếu chính là người tạo ra hồ sơ (Author), mặc định có quyền
            bool isAuthor = string.Equals(CurrentUser, task.Author, StringComparison.OrdinalIgnoreCase);

            // 2. Nếu là Admin cố định
            bool isAdmin = string.Equals(CurrentUser, "hieuna", StringComparison.OrdinalIgnoreCase) || 
                        string.Equals(CurrentUser, "hoangbh", StringComparison.OrdinalIgnoreCase);

            if (isAuthor || isAdmin)
            {
                Debug.WriteLine("[DEBUG] Quyền được cấp: TRUE");
                return true;
            }

            Debug.WriteLine("[DEBUG] Quyền bị từ chối: FALSE");
            return false;
        }

        // ──────────────────────────────────────────────
        // Lọc
        // ──────────────────────────────────────────────

        public List<TaskItem> FilterTasks(List<TaskItem> tasks, string query = "", string status = "",
            string month = "Tất cả", string year = "Tất cả")
        {
            if (string.IsNullOrEmpty(year)) year = "Tất cả";
            if (string.IsNullOrEmpty(month)) month = "Tất cả";

            var result = new List<TaskItem>();

            foreach (var t in tasks)
            {
                bool matchYear = year == "Tất cả" || t.Year.ToString() == year ||
                    (t.Year < int.Parse(year) && (t.Status == "doing" || t.Status == "sent"));

                bool matchQuery = true;
                if (!string.IsNullOrEmpty(query))
                {
                    string raw = VietnameseTextHelper.RemoveDiacritics($"{t.Title} {t.Folder} {t.GroupId}".ToLower());
                    string[] words = VietnameseTextHelper.RemoveDiacritics(query.ToLower()).Split('+', StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim()).Where(w => w.Length > 0).ToArray();
                    matchQuery = words.All(w => raw.Contains(w));
                }

                bool isOverdue = t.Status != "done" && !string.IsNullOrEmpty(t.Deadline) &&
                    System.DateTime.TryParseExact(
                        TaskItem.NormalizeDateFormat(t.Deadline), "dd/MM/yyyy", null,
                        System.Globalization.DateTimeStyles.None, out var dl) &&
                    dl.Date < System.DateTime.Today;

                bool matchStatus = status switch
                {
                    "overdue" => isOverdue,
                    "" or "all" => true,
                    _ => t.Status == status || (year != "Tất cả" && t.Year.ToString() == year && t.Status == "done")
                };

                string tStart = TaskItem.NormalizeDateFormat(t.StartDate ?? "");
                string tMonth = tStart.Split('/') is { Length: >= 2 } parts ? parts[1].TrimStart('0') : "";
                bool matchMonth = month == "Tất cả" || tMonth == month;

                if (matchQuery && matchStatus && matchMonth && matchYear)
                    result.Add(t);
            }

            result.Sort((a, b) =>
            {
                int cmp = b.Year.CompareTo(a.Year);
                return cmp != 0 ? cmp : b.Id.CompareTo(a.Id);
            });
            return result;
        }

        // ──────────────────────────────────────────────
        // CRUD
        // ──────────────────────────────────────────────

        public async Task<(bool Success, TaskItem? Task, string Error)> CreateTaskAsync(
            string title, string category, string groupId,
            string startDate, string dueDate, string deadline,
            string? targetUser = null)
        {
            title = title.Trim();
            if (string.IsNullOrEmpty(title))
                return (false, null, "Tên hồ sơ không được để trống.");

            groupId = SanitizeGroupId(groupId);
            if ((category == "dau_thau" || category == "tham_tra") && string.IsNullOrEmpty(groupId))
                return (false, null, "Loại hồ sơ này bắt buộc nhập Mã nhóm.");

            bool isPrivate = !string.IsNullOrEmpty(targetUser);

            string? reused = null;
            if (isPrivate)
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                string? privateRoot = userSettings.PrivateRootPath;
                if (!string.IsNullOrEmpty(privateRoot))
                {
                    string? customRoot = BuildPrivateCustomRoot(privateRoot, targetUser, CurrentYear);
                    if (customRoot == null) return (false, null, "Không xác định được thư mục đích cho hồ sơ mật.");
                    reused = _apiService.ClaimDeletedFolder(CurrentYear, customRoot);
                }
            }
            else
            {
                reused = _apiService.ClaimDeletedFolder(CurrentYear);
            }

            string folderName;
            int taskId;

            if (!string.IsNullOrEmpty(reused))
            {
                folderName = reused;
                var m = Regex.Match(folderName, @"(\d+)");
                taskId = m.Success ? int.Parse(m.Groups[1].Value) : _apiService.GetNextTaskId(CurrentYear);
            }
            else
            {
                taskId = _apiService.GetNextTaskId(CurrentYear);
                folderName = $"Thẩm định {taskId}_{ConfigLoader.GetFolderSuffix(CurrentUser)}";
            }

            if (isPrivate)
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                string? privateRoot = userSettings.PrivateRootPath;
                if (string.IsNullOrEmpty(privateRoot))
                {
                    return (false, null, "Chưa cấu hình thư mục hồ sơ mật.");
                }
                string? customRoot = BuildPrivateCustomRoot(privateRoot, targetUser, CurrentYear);
                if (string.IsNullOrEmpty(customRoot))
                {
                    return (false, null, "Không xác định được thư mục đích cho hồ sơ mật.");
                }
                
                string taskPath = Path.Combine(customRoot, folderName);
                if (!Directory.Exists(taskPath))
                {
                    _apiService.CreateTaskFolder(folderName, CurrentYear, customRoot);
                }
            }
            else
            {
                string? root = _apiService.GetRootPath();
                if (string.IsNullOrEmpty(root))
                {
                    return (false, null, "Đường dẫn OneDrive cục bộ trống hoặc chưa được cấu hình.");
                }
                string taskPath = Path.Combine(root, $"Năm {CurrentYear}", folderName);
                if (!Directory.Exists(taskPath))
                {
                    _apiService.CreateTaskFolder(folderName, CurrentYear);
                }
            }

            var task = new TaskItem
            {
                Id = taskId,
                Year = CurrentYear,
                Folder = folderName,
                Title = SanitizeTitle(title),
                GroupId = groupId,
                Category = category,
                Status = "doing",
                Author = ConfigLoader.GetFolderSuffix(CurrentUser),
                StartDate = startDate,
                DueDate = dueDate,
                Deadline = deadline,
                History = [$"{DateTime.Now:dd/MM HH:mm}: Tạo mới"],
                IsPrivate = isPrivate,
                TargetUser = targetUser ?? "",
                CreatedAt = DateTime.Now.ToString("dd/MM/yyyy HH:mm"),
            };

            bool saved = await _apiService.CreateTaskAsync(task);
            if (!saved)
                return (false, null, "Lỗi lưu dữ liệu.");

            _apiService.InvalidateCache();
            return (true, task, string.Empty);
        }

        public async Task<bool> RecreateTaskFromOrphanAsync(int year, string folder, bool isPrivate, string targetUser)
        {
            int taskId = -1;
            var match = Regex.Match(folder, @"Thẩm định (\d+)");
            if (match.Success)
            {
                int.TryParse(match.Groups[1].Value, out taskId);
            }

            if (taskId <= 0)
            {
                taskId = _apiService.GetNextTaskId(year);
            }

            string author = "Hệ thống";
            int underScoreIdx = folder.LastIndexOf('_');
            if (underScoreIdx >= 0 && underScoreIdx < folder.Length - 1)
            {
                author = folder.Substring(underScoreIdx + 1);
            }

            string title = $"Khôi phục hồ sơ: {folder}";

            var task = new TaskItem
            {
                Id = taskId,
                Year = year,
                Folder = folder,
                Title = title,
                Category = "khac",
                GroupId = "",
                Status = "doing",
                Author = author,
                StartDate = DateTime.Now.ToString("yyyy-MM-dd"),
                DueDate = DateTime.Now.AddDays(7).ToString("yyyy-MM-dd"),
                Deadline = DateTime.Now.AddDays(7).ToString("yyyy-MM-dd"),
                IsPrivate = isPrivate,
                TargetUser = targetUser,
                CreatedAt = DateTime.Now.ToString("dd/MM/yyyy HH:mm"),
                History = [$"{DateTime.Now:dd/MM HH:mm}: Khôi phục từ thư mục mồ côi"]
            };

            bool success = await _apiService.CreateTaskAsync(task);
            if (success)
            {
                _apiService.InvalidateCache();
            }
            return success;
        }

        public async Task<(bool Success, string Message)> UpdateStatusAsync(TaskItem task, string newStatus)
        {
            if (!CanModify(task))
                return (false, "Bạn không có quyền đổi trạng thái hồ sơ này.");

            string msg = newStatus switch
            {
                "sent" => "[NGHIEP_VU] Gửi ý kiến Zalo",
                "doing" => "[NGHIEP_VU] Nhận lại hồ sơ",
                _ => $"[HE_THONG] Chuyển: {newStatus}"
            };

            task.History.Add($"{DateTime.Now:dd/MM HH:mm}: {msg}");
            task.Status = newStatus;

            bool success = await _apiService.UpdateTaskAsync(task);
            return success ? (true, $"Đã cập nhật trạng thái hồ sơ {task.Id}.")
                           : (false, "Lỗi cập nhật trạng thái.");
        }

        public async Task<(bool Success, string Message)> EditTaskAsync(TaskItem task, TaskItem newData)
        {
            if (!CanModify(task))
                return (false, $"Hồ sơ này của {task.Author}. Bạn không có quyền sửa.");

            task.Title = SanitizeTitle(newData.Title);
            task.GroupId = SanitizeGroupId(newData.GroupId);
            task.Category = newData.Category;
            task.Deadline = newData.Deadline;
            task.EditedAt = DateTime.Now.ToString("dd/MM/yyyy HH:mm");
            task.History.Add($"{DateTime.Now:dd/MM HH:mm}: [HE_THONG] Chỉnh sửa thông tin/phân loại hồ sơ");

            bool success = await _apiService.UpdateTaskAsync(task);
            return success ? (true, "Đã cập nhật thông tin hồ sơ.")
                           : (false, "Lỗi cập nhật.");
        }

        public async Task<(bool Success, string Message)> DeleteTaskAsync(TaskItem task, bool deleteFolderPermanently = false)
        {
            if (!CanModify(task))
                return (false, "Bạn không có quyền xóa hồ sơ này.");

            _apiService.ClearFolderError();

            // Chỉ cho phép xóa vĩnh viễn nếu folder thực sự trống và UI yêu cầu
            bool isFolderEmpty = IsFolderEmpty(task);
            bool shouldDeletePermanently = isFolderEmpty && deleteFolderPermanently;

            // 1. Local: xóa vĩnh viễn hoặc đổi tên folder → _đã xóa
            bool folderOk = shouldDeletePermanently
                ? _apiService.DeleteFolderPermanently(task)
                : _apiService.MarkFolderDeleted(task);

            if (!folderOk)
            {
                string folderErr = _apiService.LastFolderError ?? "Lỗi không xác định khi truy cập ổ đĩa cục bộ.";
                return (false, $"Không thể xử lý thư mục của hồ sơ:\n{folderErr}\n\nVui lòng đóng các tệp tin đang mở bên trong thư mục này (nếu có) và thử lại.");
            }

            // 2. JSON: xóa khỏi danh sách
            bool deleted = await _apiService.DeleteTaskAsync(task);
            _apiService.InvalidateCache();
            return deleted ? (true, $"Đã xóa hồ sơ {task.Id} ({task.Year}).")
                           : (false, "Lỗi xóa hồ sơ khỏi danh sách dữ liệu.");
        }

        /// <summary>
        /// Kiểm tra xem thư mục của hồ sơ có trống hay không (bỏ qua các file hệ thống ẩn)
        /// </summary>
        public bool IsFolderEmpty(TaskItem task)
        {
            string path = GetTaskFolderPath(task);
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return true;

            try
            {
                return IsDirectoryEmptyRecursive(path);
            }
            catch
            {
                return false;
            }
        }

        private bool IsDirectoryEmptyRecursive(string path)
        {
            var files = Directory.GetFiles(path)
                .Select(Path.GetFileName)
                .Where(f => f != ".DS_Store" && f != "Thumbs.db" && f != "desktop.ini" && !f.StartsWith("~$"));
            if (files.Any()) return false;

            var dirs = Directory.GetDirectories(path);
            foreach (var dir in dirs)
            {
                var dirInfo = new DirectoryInfo(dir);
                if ((dirInfo.Attributes & FileAttributes.Hidden) != 0 || (dirInfo.Attributes & FileAttributes.System) != 0)
                    continue;

                if (!IsDirectoryEmptyRecursive(dir))
                    return false;
            }

            return true;
        }

        public async Task<(bool Success, string Message)> FinalizeTaskAsync(TaskItem task, Dictionary<string, string> finalReport)
        {
            task.FinalReport = finalReport;
            task.Status = "done";
            string log = $"{DateTime.Now:HH:mm dd/MM/yyyy}: [NGHIEP_VU] Xong - Đã rà soát báo cáo";
            if (task.History.Count == 0 || !task.History[^1].Contains("[NGHIEP_VU] Xong"))
                task.History.Add(log);

            bool success = await _apiService.UpdateTaskAsync(task);
            return success ? (true, $"Đã rà soát hồ sơ {task.Id}.")
                           : (false, "Lỗi lưu kết quả rà soát.");
        }

        // ──────────────────────────────────────────────
        // Links
        // ──────────────────────────────────────────────

        public string BuildTransferLink(TaskItem task)
        {
            string folder = Uri.EscapeDataString(task.Folder ?? "Thư mục chung");
            string ip = GetLanIp();
            return $"http://{ip}:{ConfigLoader.ApiPort}/transfer?folder={folder}";
        }

        // ──────────────────────────────────────────────
        // Tiện ích
        // ──────────────────────────────────────────────

        public static string SanitizeGroupId(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return Regex.Replace(text.Trim().ToUpper(), @"[\\/*?:\""<>|]", "-");
        }

        public string GetTaskFolderPath(TaskItem task)
        {
            int year = task.Year > 0 ? task.Year : CurrentYear;
            string? root = null;

            if (task.IsActuallyPrivate)
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                root = userSettings.PrivateRootPath;
            }

            if (string.IsNullOrEmpty(root))
            {
                root = _apiService.GetRootPath();
            }

            if (string.IsNullOrEmpty(root)) return "";
            string? path = ConfigLoader.BuildPrivateTaskPath(root, year, task.Folder, task.TargetUser);
            return path ?? Path.Combine(root, $"Năm {year}", task.Folder);
        }

        private static string GetLanIp()
        {
            try
            {
                using var socket = new System.Net.Sockets.Socket(
                    System.Net.Sockets.AddressFamily.InterNetwork,
                    System.Net.Sockets.SocketType.Dgram, 0);
                socket.Connect("8.8.8.8", 1);
                var ep = socket.LocalEndPoint as System.Net.IPEndPoint;
                return ep?.Address.ToString() ?? "127.0.0.1";
            }
            catch
            {
                return "127.0.0.1";
            }
        }

        private static string SanitizeTitle(string title)
        {
            if (string.IsNullOrEmpty(title)) return title;
            return title.Replace('\n', ' ').Replace('\r', ' ').Trim();
        }

        private static string? BuildPrivateCustomRoot(string privateRoot, string? targetUser, int year)
        {
            if (string.IsNullOrEmpty(targetUser)) return null;
            string? privateName = ConfigLoader.IsPrivateRootOwner()
                ? ConfigLoader.GetPrivateNameForUser(targetUser)
                : null;
            if (ConfigLoader.IsPrivateRootOwner() && string.IsNullOrEmpty(privateName)) return null;
            if (ConfigLoader.IsPrivateRootOwner())
                return Path.Combine(privateRoot, privateName, $"Năm {year}");
            return Path.Combine(privateRoot, $"Năm {year}");
        }

        public void InvalidateCache()
        {
            _apiService.InvalidateCache();
        }
    }
}
