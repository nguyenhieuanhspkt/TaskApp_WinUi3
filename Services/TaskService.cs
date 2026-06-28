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

namespace TaskApp_WinUI3.Services
{
    public class TaskService
    {
        private readonly ApiService _apiService;
        private readonly GraphApiService _graphService;
        private readonly HttpClient _httpClient;

        public string CurrentUser { get; }
        public int CurrentYear { get; set; }

        private static readonly HashSet<string> DefaultAdminUsers = new(StringComparer.OrdinalIgnoreCase)
        {
            "hieuna_3", "vt4", "admin"
        };

        private static readonly string ConfigPath = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory, "shared_folder_config.json");

        public TaskService(ApiService apiService, string currentUser, int currentYear)
        {
            _apiService = apiService;
            _graphService = new GraphApiService();
            _httpClient = new HttpClient();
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

        public bool IsAdmin
        {
            get
            {
                var config = LoadSharedFolderConfig();
                if (config.TryGetValue("admin_users", out var adminListObj) &&
                    adminListObj is JsonElement adminListEl &&
                    adminListEl.ValueKind == JsonValueKind.Array)
                {
                    var adminList = JsonSerializer.Deserialize<List<string>>(adminListEl.GetRawText());
                    if (adminList != null && adminList.Count > 0)
                    {
                        return adminList.Any(a => string.Equals(a, CurrentUser, StringComparison.OrdinalIgnoreCase));
                    }
                }
                return DefaultAdminUsers.Contains(CurrentUser);
            }
        }

        public bool CanModify(TaskItem task)
        {
            if (task.Status == "done")
                return IsAdmin;
            return IsAdmin || string.Equals(task.Author, CurrentUser, StringComparison.OrdinalIgnoreCase);
        }

        public bool CanAccessFolder(TaskItem task)
        {
            if (task.Status == "done")
                return IsAdmin;
            return IsAdmin || string.Equals(task.Author, CurrentUser, StringComparison.OrdinalIgnoreCase);
        }

        // ──────────────────────────────────────────────
        // Lọc
        // ──────────────────────────────────────────────

        public List<TaskItem> FilterTasks(List<TaskItem> tasks, string query = "", string status = "",
            string month = "Tất cả", string year = "Tất cả")
        {
            var result = new List<TaskItem>();

            foreach (var t in tasks)
            {
                bool matchYear = year == "Tất cả" || t.Year.ToString() == year ||
                    (t.Year < int.Parse(year) && (t.Status == "doing" || t.Status == "sent"));

                bool matchQuery = true;
                if (!string.IsNullOrEmpty(query))
                {
                    string raw = $"{t.Title} {t.Folder} {t.GroupId}".ToLower();
                    string[] words = query.ToLower().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    matchQuery = words.All(w => raw.Contains(w));
                }

                bool matchStatus = string.IsNullOrEmpty(status) || t.Status == status;

                string tMonth = t.StartDate?.Split('-') is { Length: >= 2 } parts ? parts[1].TrimStart('0') : "";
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
                taskId = m.Success ? int.Parse(m.Groups[1].Value) : await _apiService.GetMaxPhysicalIdAsync(CurrentYear) + 1;
            }
            else
            {
                taskId = await _apiService.GetMaxPhysicalIdAsync(CurrentYear) + 1;
                folderName = $"Thẩm định {taskId}_{CurrentUser}";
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
                Title = title,
                GroupId = groupId,
                Category = category,
                Status = "doing",
                Author = CurrentUser,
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

            if (isPrivate)
            {
                System.Diagnostics.Debug.WriteLine($"[TaskService] Đã tạo private task cho {targetUser} trên private root. Cloud Graph API được bỏ qua.");
            }
            else
            {
                await _apiService.CreateAndSecureFolderAsync(folderName, CurrentYear);
                await RestrictFolderPermissionsAsync(task);
            }

            return (true, task, string.Empty);
        }

        public async Task<(bool Success, string Message)> UpdateStatusAsync(TaskItem task, string newStatus)
        {
            if (!CanModify(task))
                return (false, "Bạn không có quyền đổi trạng thái hồ sơ này.");

            string msg = newStatus switch
            {
                "sent" => "[NGHIEP_VU] Gửi ý kiến Zalo",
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

            task.Title = newData.Title;
            task.GroupId = SanitizeGroupId(newData.GroupId);
            task.Deadline = newData.Deadline;
            task.EditedAt = DateTime.Now.ToString("dd/MM/yyyy HH:mm");
            task.History.Add($"{DateTime.Now:dd/MM HH:mm}: [HE_THONG] Chỉnh sửa thông tin/phân loại hồ sơ");

            bool success = await _apiService.UpdateTaskAsync(task);
            return success ? (true, "Đã cập nhật thông tin hồ sơ.")
                           : (false, "Lỗi cập nhật.");
        }

        public async Task<(bool Success, string Message)> DeleteTaskAsync(TaskItem task)
        {
            if (!CanModify(task))
                return (false, "Bạn không có quyền xóa hồ sơ này.");

            // 1. Local: đổi tên folder → _đã xóa
            _apiService.MarkFolderDeleted(task.Folder, task.Year);

            // 2. Cloud: đổi tên folder → _đã xóa (dùng admin token)
            try
            {
                await _apiService.RenameFolderOnDeleteAsync(task.Folder, task.Year);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TaskService] Lỗi rename Cloud folder: {ex.Message}");
            }

            // 3. Cloud: thu hồi toàn bộ permissions (dùng admin token)
            try
            {
                await RemoveFolderPermissionsOnDeleteAsync(task);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TaskService] Lỗi cleanup permissions: {ex.Message}");
            }

            // 4. JSON: xóa khỏi danh sách
            bool deleted = await _apiService.DeleteTaskAsync(task);
            _apiService.InvalidateCache();
            return deleted ? (true, $"Đã xóa hồ sơ {task.Id} ({task.Year}).")
                           : (false, "Lỗi xóa hồ sơ.");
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
        // OneDrive Permissions
        // ──────────────────────────────────────────────

        /// <summary>
        /// Thu hồi toàn bộ permissions của folder trên Cloud khi xóa.
        /// Tìm folder theo tên gốc, fallback tên _đã xóa.
        /// </summary>
        private async Task RemoveFolderPermissionsOnDeleteAsync(TaskItem task)
        {
            var (admin, _) = SettingsService.LoadSettings();
            string tenantId = admin.TenantId;
            string clientId = admin.ClientId;
            string driveId = admin.DriveId;
            string rootFolderId = admin.RootFolderId;

            if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(driveId)) return;

            var graphService = new GraphApiService();
            string? token = await graphService.GetAdminAccessTokenSilentAsync(tenantId, clientId);
            if (string.IsNullOrEmpty(token))
                token = await graphService.GetAccessTokenSilentAsync(tenantId, clientId);
            if (string.IsNullOrEmpty(token)) return;

            try
            {
                string? yearFolderId = await graphService.GetYearFolderIdAsync(token, driveId, rootFolderId, task.Year);
                if (string.IsNullOrEmpty(yearFolderId)) return;

                // Tìm folder theo tên gốc, fallback tên đã _đã xóa
                string? folderItemId = await graphService.FindFolderIdByNameAsync(token, driveId, yearFolderId, task.Folder);
                if (string.IsNullOrEmpty(folderItemId))
                    folderItemId = await graphService.FindFolderIdByNameAsync(token, driveId, yearFolderId, task.Folder + "_đã xóa");
                if (string.IsNullOrEmpty(folderItemId)) return;

                await graphService.RemoveFolderPermissionsAsync(token, driveId, folderItemId);
                System.Diagnostics.Debug.WriteLine($"[TaskService] Đã thu hồi permissions folder {task.Folder}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TaskService] Lỗi RemoveFolderPermissionsOnDeleteAsync: {ex.Message}");
            }
        }

        public async Task RestrictFolderPermissionsAsync(TaskItem task)
        {
            var config = LoadSharedFolderConfig();
            if (config.Count == 0) return;

            if (!config.TryGetValue("active_host", out var hostObj) || hostObj is not JsonElement hostEl)
                return;
            string activeHost = hostEl.GetString() ?? "";

            if (!config.TryGetValue("hosts", out var hostsObj) || hostsObj is not JsonElement hostsEl)
                return;

            var hosts = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(hostsEl.GetRawText());
            if (hosts == null || !hosts.TryGetValue(activeHost, out var hostInfoEl))
                return;

            string ownerUsername = "";
            string parentFolderId = "";

            if (hostInfoEl.TryGetProperty("owner_username", out var ownerProp))
                ownerUsername = ownerProp.GetString() ?? "";
            if (hostInfoEl.TryGetProperty("onedrive_parent_folder_id", out var parentProp))
                parentFolderId = parentProp.GetString() ?? "";

            if (string.IsNullOrEmpty(parentFolderId) || string.IsNullOrEmpty(ownerUsername))
                return;

            string ownerEmail = $"{ownerUsername.ToLower()}.vinhtan4tpp@evn.com.vn";
            string creatorEmail = $"{task.Author.ToLower()}.vinhtan4tpp@evn.com.vn";

            var (admin, user) = SettingsService.LoadSettings();
            string tenantId = admin.TenantId;
            string clientId = admin.ClientId;

            // Ưu tiên dùng Admin token để restrict permissions (proxy pattern)
            string? token = await _graphService.GetAdminAccessTokenSilentAsync(tenantId, clientId);
            if (string.IsNullOrEmpty(token))
            {
                token = await _graphService.GetAccessTokenSilentAsync(tenantId, clientId);
            }
            if (string.IsNullOrEmpty(token)) return;

            string driveId = admin.DriveId;
            string rootFolderId = admin.RootFolderId;

            try
            {
                string? yearFolderId = await _graphService.GetYearFolderIdAsync(token, driveId, rootFolderId, task.Year);
                if (string.IsNullOrEmpty(yearFolderId)) return;

                string? folderItemId = await _graphService.FindFolderIdByNameAsync(token, driveId, yearFolderId, task.Folder);
                if (string.IsNullOrEmpty(folderItemId)) return;

                var perms = await _graphService.GetFolderPermissionsAsync(token, driveId, folderItemId);
                foreach (var perm in perms)
                {
                    string email = perm.Value.ToLower();
                    if (string.IsNullOrEmpty(email)) continue;

                    if (email == creatorEmail || email == ownerEmail) continue;

                    await _graphService.DeleteFolderPermissionAsync(token, driveId, folderItemId, perm.Key);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TaskService] Lỗi restrict permissions: {ex.Message}");
            }
        }

        // ──────────────────────────────────────────────
        // Links
        // ──────────────────────────────────────────────

        public string GetOneDrivePermissionLink(TaskItem task)
        {
            var config = LoadSharedFolderConfig();
            if (config.Count == 0) return "";

            if (!config.TryGetValue("active_host", out var hostObj) || hostObj is not JsonElement hostEl)
                return "";
            string activeHost = hostEl.GetString() ?? "";

            if (!config.TryGetValue("hosts", out var hostsObj) || hostsObj is not JsonElement hostsEl)
                return "";

            var hosts = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(hostsEl.GetRawText());
            if (hosts == null || !hosts.TryGetValue(activeHost, out var hostInfoEl))
                return "";

            string baseUrl = "";
            string parentId = "";

            if (hostInfoEl.TryGetProperty("onedrive_web_base_url", out var urlProp))
                baseUrl = urlProp.GetString() ?? "";
            if (hostInfoEl.TryGetProperty("onedrive_parent_folder_id", out var idProp))
                parentId = idProp.GetString() ?? "";

            if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(parentId))
                return "";

            int year = task.Year > 0 ? task.Year : CurrentYear;
            string relativePath = $"Năm {year}/{task.Folder}";
            parentId = parentId.TrimEnd('/');
            string fullPath = $"{parentId}/{relativePath}";
            string encoded = Uri.EscapeDataString(fullPath);
            string separator = baseUrl.Contains('?') ? "&" : "?";
            return $"{baseUrl}{separator}id={encoded}";
        }

        public string BuildTransferLink(TaskItem task)
        {
            string folder = Uri.EscapeDataString(task.Folder ?? "Thư mục chung");
            string ip = GetLanIp();
            return $"http://{ip}:3000/transfer?folder={folder}";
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

        public void InvalidateCache()
        {
            _apiService.InvalidateCache();
        }
    }
}
