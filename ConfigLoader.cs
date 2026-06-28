using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Diagnostics;
using System.Linq;
using Windows.ApplicationModel;

namespace TaskApp_WinUI3.Helpers
{
    // Dùng để map cấu trúc JSON
    public class ConfigData
    {
        public string SharedFolderUrl { get; set; } = string.Empty;
        public string TenantId { get; set; } = string.Empty;
        public string ClientId { get; set; } = string.Empty;
        public Dictionary<string, string> UserPaths { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> UserEmails { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> UserPrivateNames { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public static class ConfigLoader
    {
        // 1. Biến lưu trạng thái User toàn cục
        public static string CurrentUser { get; set; } = string.Empty;

        // 2. Cấu hình MSAL/Graph API toàn cục
        public static string SharedFolderUrl { get; private set; } = string.Empty;
        public static string TenantId { get; private set; } = string.Empty;
        public static string ClientId { get; private set; } = string.Empty;

        // 3. Cache đường dẫn để tối ưu tốc độ
        private static Dictionary<string, string> _cachedPaths = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _cachedEmails = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _cachedPrivateNames = new(StringComparer.OrdinalIgnoreCase);

        // Kiểm tra tiến trình OneDrive
        public static bool IsOneDriveRunning()
        {
            return Process.GetProcessesByName("OneDrive").Any();
        }

        // 3. Khởi tạo cấu hình (Gọi trong App.xaml.cs)
        public static void Initialize()
        {
            string? filePath = null;

            // 1. Thử tìm trong thư mục cài đặt của gói ứng dụng (chỉ khi chạy Packaged)
            try
            {
                filePath = Path.Combine(Package.Current.InstalledLocation.Path, "config.json");
            }
            catch (Exception)
            {
                // Không có package identity (chạy Unpackaged) -> Bỏ qua và chuyển sang kiểm tra thư mục BaseDirectory
            }

            // 2. Nếu không thấy, thử tìm ở thư mục chứa file .exe (Dùng khi chạy Debug/Unpackaged)
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                filePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
            }

            // 3. Nếu vẫn không thấy, log lỗi
            if (!File.Exists(filePath))
            {
                Debug.WriteLine($"[ERROR] Không tìm thấy file config.json tại cả 2 vị trí:");
                return;
            }

            // 4. Đọc và phân tích file
            try
            {
                string jsonString = File.ReadAllText(filePath);
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var config = JsonSerializer.Deserialize<ConfigData>(jsonString, options);

                if (config != null)
                {
                    if (!string.IsNullOrEmpty(config.SharedFolderUrl))
                    {
                        SharedFolderUrl = config.SharedFolderUrl;
                    }
                    if (!string.IsNullOrEmpty(config.TenantId))
                    {
                        TenantId = config.TenantId;
                    }
                    if (!string.IsNullOrEmpty(config.ClientId))
                    {
                        ClientId = config.ClientId;
                    }
                    if (config.UserPaths != null)
                    {
                        _cachedPaths = config.UserPaths;
                    }
                    if (config.UserEmails != null)
                    {
                        _cachedEmails = config.UserEmails;
                    }
                    if (config.UserPrivateNames != null)
                    {
                        _cachedPrivateNames = config.UserPrivateNames;
                    }
                }
                Debug.WriteLine($"[INFO] Load cấu hình thành công với {_cachedPaths.Count} user và {_cachedEmails.Count} email. Folder URL: {SharedFolderUrl}");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ERROR] Lỗi đọc cấu hình: {ex.Message}");
            }
        }

        // 4. Lấy đường dẫn cho CurrentUser
        public static string? GetPathForCurrentUser()
        {
            if (string.IsNullOrEmpty(CurrentUser)) return null;
            _cachedPaths.TryGetValue(CurrentUser, out string? path);
            return path;
        }

        // 5. Lấy đường dẫn cho một User cụ thể
        public static string? GetPathForUser(string username)
        {
            if (_cachedPaths.TryGetValue(username, out string? path))
            {
                return path;
            }
            Debug.WriteLine($"[ERROR] Không tìm thấy cấu hình đường dẫn cho user: {username}");
            return null;
        }

        public static Dictionary<string, string> UserEmails => _cachedEmails;

        // 6. Hàm kiểm tra hợp lệ: Tồn tại trong JSON VÀ tồn tại thư mục trên ổ đĩa
        public static bool IsUserPathValid(string username)
        {
            string? path = GetPathForUser(username);
            return !string.IsNullOrEmpty(path) && Directory.Exists(path);
        }
        // 7. Lấy Email cho một User cụ thể
        public static string? GetEmailForUser(string username)
        {
            if (string.IsNullOrEmpty(username)) return null;
            _cachedEmails.TryGetValue(username, out string? email);
            return email;
        }

        // 8. Lấy Private Folder Name cho một User cụ thể (VD: "Kietnht" → "Kiệt")
        public static string? GetPrivateNameForUser(string username)
        {
            if (string.IsNullOrEmpty(username)) return null;
            _cachedPrivateNames.TryGetValue(username, out string? name);
            return name;
        }
    }
}