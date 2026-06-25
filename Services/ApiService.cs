using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.Helpers;

namespace TaskApp_WinUI3.Services
{
    public class ApiService
    {
        private readonly HttpClient _httpClient;
        private const string BaseUrl = "http://127.0.0.1:8000";

        public bool IsOffline { get; private set; }

        public ApiService()
        {
            _httpClient = new HttpClient();
        }

        /// <summary>
        /// Hàm nạp toàn bộ dữ liệu gói thầu Tổ Thẩm Định từ SharePoint List (nếu Online) hoặc từ File JSON cục bộ (nếu Offline)
        /// </summary>
        public async Task<List<TaskItem>> GetTasksAsync()
        {
            // 1. Thử nạp trực tiếp từ SharePoint List qua Graph API (Online)
            try
            {
                var (admin, _) = SettingsService.LoadSettings();
                string tenantId = admin.TenantId;
                string clientId = admin.ClientId;
                string siteId = admin.SiteId;
                string listId = admin.ListId;

                if (!string.IsNullOrEmpty(clientId) && !string.IsNullOrEmpty(siteId) && !string.IsNullOrEmpty(listId))
                {
                    var graphService = new GraphApiService();
                    string? accessToken = await graphService.GetAccessTokenSilentAsync(tenantId, clientId);
                    if (!string.IsNullOrEmpty(accessToken))
                    {
                        var sharePointService = new SharePointListService();
                        var listTasks = await sharePointService.GetListItemsAsync(accessToken, siteId, listId);
                        if (listTasks != null)
                        {
                            IsOffline = false;
                            System.Diagnostics.Debug.WriteLine($"[ApiService] Nạp dữ liệu thành công từ SharePoint List ({listTasks.Count} hồ sơ).");
                            
                            // Sắp xếp danh sách (Năm giảm dần, ID giảm dần)
                            listTasks.Sort((a, b) =>
                            {
                                int yearCompare = b.Year.CompareTo(a.Year);
                                if (yearCompare != 0) return yearCompare;
                                return b.Id.CompareTo(a.Id);
                            });
                            return listTasks;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi nạp dữ liệu từ SharePoint List: {ex.Message}");
            }

            // 2. Fallback: Nạp cục bộ từ máy tính (Offline)
            System.Diagnostics.Debug.WriteLine("[ApiService] Không có kết nối Cloud/SharePoint. Chuyển sang chế độ Offline (Nạp JSON cục bộ)...");
            IsOffline = true;
            return LoadTasksFromLocalJson();
        }

        /// <summary>
        /// Tạo mới Task trên SharePoint List (nếu online).
        /// </summary>
        public async Task<bool> CreateTaskAsync(TaskItem task)
        {
            try
            {
                var (admin, _) = SettingsService.LoadSettings();
                string tenantId = admin.TenantId;
                string clientId = admin.ClientId;
                string siteId = admin.SiteId;
                string listId = admin.ListId;

                if (!string.IsNullOrEmpty(clientId) && !string.IsNullOrEmpty(siteId) && !string.IsNullOrEmpty(listId))
                {
                    var graphService = new GraphApiService();
                    string? accessToken = await graphService.GetAccessTokenSilentAsync(tenantId, clientId);
                    if (!string.IsNullOrEmpty(accessToken))
                    {
                        var sharePointService = new SharePointListService();
                        string? newItemId = await sharePointService.AddListItemAsync(accessToken, siteId, listId, task);
                        if (!string.IsNullOrEmpty(newItemId))
                        {
                            task.SharePointItemId = newItemId;
                            if (int.TryParse(newItemId, out int idVal))
                            {
                                task.Id = idVal;
                            }
                            IsOffline = false;
                            return true;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi tạo Task trên SharePoint: {ex.Message}");
            }

            IsOffline = true;
            return false;
        }

        /// <summary>
        /// Cập nhật Task trên SharePoint List (nếu online).
        /// </summary>
        public async Task<bool> UpdateTaskAsync(TaskItem task)
        {
            try
            {
                var (admin, _) = SettingsService.LoadSettings();
                string tenantId = admin.TenantId;
                string clientId = admin.ClientId;
                string siteId = admin.SiteId;
                string listId = admin.ListId;

                if (!string.IsNullOrEmpty(clientId) && !string.IsNullOrEmpty(siteId) && !string.IsNullOrEmpty(listId) && !string.IsNullOrEmpty(task.SharePointItemId))
                {
                    var graphService = new GraphApiService();
                    string? accessToken = await graphService.GetAccessTokenSilentAsync(tenantId, clientId);
                    if (!string.IsNullOrEmpty(accessToken))
                    {
                        var sharePointService = new SharePointListService();
                        bool success = await sharePointService.UpdateListItemAsync(accessToken, siteId, listId, task.SharePointItemId, task);
                        if (success)
                        {
                            IsOffline = false;
                            return true;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi cập nhật Task trên SharePoint: {ex.Message}");
            }

            IsOffline = true;
            return false;
        }

        /// <summary>
        /// Xóa Task trên SharePoint List (nếu online).
        /// </summary>
        public async Task<bool> DeleteTaskAsync(TaskItem task)
        {
            try
            {
                var (admin, _) = SettingsService.LoadSettings();
                string tenantId = admin.TenantId;
                string clientId = admin.ClientId;
                string siteId = admin.SiteId;
                string listId = admin.ListId;

                if (!string.IsNullOrEmpty(clientId) && !string.IsNullOrEmpty(siteId) && !string.IsNullOrEmpty(listId) && !string.IsNullOrEmpty(task.SharePointItemId))
                {
                    var graphService = new GraphApiService();
                    string? accessToken = await graphService.GetAccessTokenSilentAsync(tenantId, clientId);
                    if (!string.IsNullOrEmpty(accessToken))
                    {
                        var sharePointService = new SharePointListService();
                        bool success = await sharePointService.DeleteListItemAsync(accessToken, siteId, listId, task.SharePointItemId);
                        if (success)
                        {
                            IsOffline = false;
                            return true;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi xóa Task trên SharePoint: {ex.Message}");
            }

            IsOffline = true;
            return false;
        }

        /// <summary>
        /// Đọc trực tiếp các file tasks.json cục bộ và merge dữ liệu (Offline Mode)
        /// </summary>
        private List<TaskItem> LoadTasksFromLocalJson()
        {
            var allTasks = new List<TaskItem>();
            try
            {
                string? oneDriveRoot = null;

                // 1. Thử lấy đường dẫn cục bộ từ SettingsService trước
                try
                {
                    var (_, userSettings) = SettingsService.LoadSettings();
                    if (!string.IsNullOrEmpty(userSettings.LocalRootPath) && Directory.Exists(userSettings.LocalRootPath))
                    {
                        oneDriveRoot = userSettings.LocalRootPath;
                    }
                }
                catch { }

                // 2. Nếu trống hoặc không tồn tại, fallback lấy từ ConfigLoader
                if (string.IsNullOrEmpty(oneDriveRoot))
                {
                    oneDriveRoot = ConfigLoader.GetPathForCurrentUser();
                }

                if (string.IsNullOrEmpty(oneDriveRoot) || !Directory.Exists(oneDriveRoot))
                {
                    System.Diagnostics.Debug.WriteLine("[Offline Mode] Không tìm thấy đường dẫn OneDrive cục bộ hợp lệ để load JSON.");
                    return [];
                }

                // Quét qua các năm
                int[] years = { 2025, 2026 };
                foreach (int year in years)
                {
                    string jsonPath = Path.Combine(oneDriveRoot, $"Năm {year}", "TaskApp", "tasks.json");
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
                                    // Đảm bảo trường Year được gán chuẩn nếu file JSON thiếu
                                    if (t.Year == 0) t.Year = year;
                                }
                                allTasks.AddRange(tasks);
                            }
                        }
                        catch (Exception fileEx)
                        {
                            System.Diagnostics.Debug.WriteLine($"[Offline Mode] Lỗi đọc file JSON năm {year}: {fileEx.Message}");
                        }
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine($"[Offline Mode] Không tìm thấy file JSON tại: {jsonPath}");
                    }
                }

                // Sắp xếp danh sách giống cơ chế của Backend (Năm giảm dần, ID giảm dần)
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
        /// Tạo và bảo mật thư mục trên Cloud (OneDrive).
        /// Thực hiện: Tạo -> Gửi invite để ngắt thừa kế -> Lấy danh sách quyền -> Xóa quyền của user không liên quan.
        /// </summary>
        public async Task<bool> CreateAndSecureFolderAsync(string folderName, int year)
        {
            try
            {
                var (admin, user) = SettingsService.LoadSettings();
                string tenantId = admin.TenantId;
                string clientId = admin.ClientId;
                string driveId = admin.DriveId;
                string rootFolderId = admin.RootFolderId;
                string userEmail = user.UserEmail;

                if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(driveId) || string.IsNullOrEmpty(rootFolderId))
                {
                    System.Diagnostics.Debug.WriteLine("[ApiService] Cấu hình OneDrive Cloud chưa đầy đủ. Không thể tạo thư mục.");
                    return false;
                }

                var graphService = new GraphApiService();
                string? accessToken = await graphService.GetAccessTokenSilentAsync(tenantId, clientId);
                if (string.IsNullOrEmpty(accessToken))
                {
                    System.Diagnostics.Debug.WriteLine("[ApiService] Lấy token silent thất bại khi tạo thư mục.");
                    return false;
                }

                // 1. Tìm ID của thư mục Năm {year}
                string? yearFolderId = await graphService.GetYearFolderIdAsync(accessToken, driveId, rootFolderId, year);
                if (string.IsNullOrEmpty(yearFolderId))
                {
                    System.Diagnostics.Debug.WriteLine($"[ApiService] Không tìm thấy thư mục Năm {year} trên OneDrive. Tiến hành tự động tạo mới...");
                    yearFolderId = await graphService.CreateCloudFolderAsync(accessToken, driveId, rootFolderId, $"Năm {year}");
                    if (string.IsNullOrEmpty(yearFolderId))
                    {
                        System.Diagnostics.Debug.WriteLine($"[ApiService] Lỗi tự động tạo thư mục Năm {year} trên OneDrive.");
                        return false;
                    }
                }

                // 2. Tạo thư mục công việc mới
                string? folderItemId = await graphService.CreateCloudFolderAsync(accessToken, driveId, yearFolderId, folderName);
                if (string.IsNullOrEmpty(folderItemId))
                {
                    System.Diagnostics.Debug.WriteLine($"[ApiService] Không tạo được thư mục {folderName} dưới thư mục Năm {year}.");
                    return false;
                }

                // 3. Phân giải email Admin/Trưởng phòng từ Drive/Folder Owner
                string? ownerEmail = await graphService.GetFolderOwnerEmailAsync(accessToken, driveId, rootFolderId);
                if (string.IsNullOrEmpty(ownerEmail))
                {
                    ownerEmail = await graphService.GetDriveOwnerEmailAsync(accessToken, driveId);
                }
                System.Diagnostics.Debug.WriteLine($"[ApiService] Admin/Owner email được xác định: {ownerEmail}");

                // 4. Mời người tạo (Creator) và Admin/Owner explicitly với quyền write để phá vỡ tính kế thừa (Break Inheritance)
                if (!string.IsNullOrEmpty(userEmail))
                {
                    System.Diagnostics.Debug.WriteLine($"[ApiService] Mời Creator: {userEmail} với quyền ghi.");
                    await graphService.InviteUserToFolderAsync(accessToken, driveId, folderItemId, userEmail, "write");
                }

                if (!string.IsNullOrEmpty(ownerEmail) && !string.Equals(ownerEmail, userEmail, StringComparison.OrdinalIgnoreCase))
                {
                    System.Diagnostics.Debug.WriteLine($"[ApiService] Mời Admin/Owner: {ownerEmail} với quyền ghi.");
                    await graphService.InviteUserToFolderAsync(accessToken, driveId, folderItemId, ownerEmail, "write");
                }

                // 5. Quét danh sách quyền hiện tại của thư mục và thu hồi quyền của các specialists khác
                var perms = await graphService.GetFolderPermissionsAsync(accessToken, driveId, folderItemId);
                foreach (var perm in perms)
                {
                    string permId = perm.Key;
                    string email = perm.Value;
                    if (!string.IsNullOrEmpty(email))
                    {
                        bool isCreator = !string.IsNullOrEmpty(userEmail) && string.Equals(email, userEmail, StringComparison.OrdinalIgnoreCase);
                        bool isAdmin = !string.IsNullOrEmpty(ownerEmail) && string.Equals(email, ownerEmail, StringComparison.OrdinalIgnoreCase);

                        if (!isCreator && !isAdmin)
                        {
                            System.Diagnostics.Debug.WriteLine($"[ApiService] Tiến hành thu hồi quyền của user không liên quan: {email} (Perm ID: {permId})");
                            await graphService.DeleteFolderPermissionAsync(accessToken, driveId, folderItemId, permId);
                        }
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Ngoại lệ khi tạo và bảo mật thư mục: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Đổi tên thư mục trên Cloud thêm hậu tố '_đã xóa' khi xóa hồ sơ.
        /// </summary>
        public async Task<bool> RenameFolderOnDeleteAsync(string folderName, int year)
        {
            try
            {
                var (admin, _) = SettingsService.LoadSettings();
                string tenantId = admin.TenantId;
                string clientId = admin.ClientId;
                string driveId = admin.DriveId;
                string rootFolderId = admin.RootFolderId;

                if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(driveId) || string.IsNullOrEmpty(rootFolderId))
                {
                    System.Diagnostics.Debug.WriteLine("[ApiService] Cấu hình OneDrive Cloud chưa đầy đủ. Không thể đổi tên thư mục.");
                    return false;
                }

                var graphService = new GraphApiService();
                string? accessToken = await graphService.GetAccessTokenSilentAsync(tenantId, clientId);
                if (string.IsNullOrEmpty(accessToken))
                {
                    System.Diagnostics.Debug.WriteLine("[ApiService] Lấy token silent thất bại khi đổi tên thư mục.");
                    return false;
                }

                // 1. Tìm ID thư mục Năm {year}
                string? yearFolderId = await graphService.GetYearFolderIdAsync(accessToken, driveId, rootFolderId, year);
                if (string.IsNullOrEmpty(yearFolderId))
                {
                    System.Diagnostics.Debug.WriteLine($"[ApiService] Không tìm thấy thư mục Năm {year} để tìm đổi tên thư mục con.");
                    return false;
                }

                // 2. Tìm ID của thư mục con cần đổi tên
                string? folderItemId = await graphService.FindFolderIdByNameAsync(accessToken, driveId, yearFolderId, folderName);
                if (string.IsNullOrEmpty(folderItemId))
                {
                    System.Diagnostics.Debug.WriteLine($"[ApiService] Không tìm thấy thư mục con '{folderName}' dưới Năm {year} để đổi tên.");
                    return false;
                }

                // 3. Đổi tên thư mục sang có hậu tố '_đã xóa'
                string suffix = "_đã xóa";
                if (folderName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    return true; // Đã đổi tên trước đó
                }

                string newName = folderName + suffix;
                System.Diagnostics.Debug.WriteLine($"[ApiService] Đổi tên thư mục '{folderName}' sang '{newName}'...");
                return await graphService.RenameCloudFolderAsync(accessToken, driveId, folderItemId, newName);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApiService] Ngoại lệ khi đổi tên thư mục khi xóa: {ex.Message}");
                return false;
            }
        }
    }
}