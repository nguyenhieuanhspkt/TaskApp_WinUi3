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
                    string raw = $"{t.Title} {t.Folder} {t.GroupId}".ToLower();
                    string[] words = query.ToLower().Split('+', StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim()).Where(w => w.Length > 0).ToArray();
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
                    _ => t.Status == status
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

            string? reused = isPrivate ? null : _apiService.ClaimDeletedFolder(CurrentYear);
            string folderName;
            int taskId;

            if (!string.IsNullOrEmpty(reused))
            {
                folderName = reused;
                var m = Regex.Match(folderName, @"(\d+)");
                taskId = m.Success ? int.Parse(m.Groups[1].Value) : _apiService.GetMaxPhysicalIdAsync(CurrentYear) + 1;
            }
            else
            {
                taskId = _apiService.GetMaxPhysicalIdAsync(CurrentYear) + 1;
                folderName = $"Thẩm định {taskId}_{ConfigLoader.GetFolderSuffix(CurrentUser)}";
            }

            if (isPrivate)
            {
                var (_, userSettings) = SettingsService.LoadSettings();
                string? privateRoot = userSettings.PrivateRootPath;
                string? privateName = ConfigLoader.GetPrivateNameForUser(targetUser!);
                if (string.IsNullOrEmpty(privateRoot) || string.IsNullOrEmpty(privateName))
                {
                    return (false, null, "Chưa cấu hình thư mục hồ sơ mật.");
                }
                string customRoot = System.IO.Path.Combine(privateRoot, $"Năm {CurrentYear}", privateName);
                _apiService.CreateTaskFolder(folderName, CurrentYear, customRoot);
            }
            else
            {
                _apiService.CreateTaskFolder(folderName, CurrentYear);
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

            // Chỉ cho phép xóa vĩnh viễn nếu folder thực sự trống và UI yêu cầu
            bool isFolderEmpty = IsFolderEmpty(task);
            bool shouldDeletePermanently = isFolderEmpty && deleteFolderPermanently;

            // 1. Local: xóa vĩnh viễn hoặc đổi tên folder → _đã xóa
            bool folderOk = shouldDeletePermanently
                ? _apiService.DeleteFolderPermanently(task)
                : _apiService.MarkFolderDeleted(task);

            if (!folderOk)
                System.Diagnostics.Debug.WriteLine($"[TaskService] Folder operation FAILED for task {task.Id} (Folder='{task.Folder}'), vẫn tiếp tục xoá JSON");

            // 2. JSON: xóa khỏi danh sách
            bool deleted = await _apiService.DeleteTaskAsync(task);
            _apiService.InvalidateCache();
            return deleted ? (true, $"Đã xóa hồ sơ {task.Id} ({task.Year}).")
                           : (false, "Lỗi xóa hồ sơ.");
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
                var files = Directory.GetFiles(path)
                    .Select(Path.GetFileName)
                    .Where(f => f != ".DS_Store" && f != "Thumbs.db" && f != "desktop.ini");
                var dirs = Directory.GetDirectories(path);

                return !files.Any() && !dirs.Any();
            }
            catch
            {
                return false;
            }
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
            string? root = ConfigLoader.GetPathForCurrentUser();
            if (string.IsNullOrEmpty(root)) return "";
            return Path.Combine(root, $"Năm {year}", task.Folder);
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

        public void InvalidateCache()
        {
            _apiService.InvalidateCache();
        }
    }
}
