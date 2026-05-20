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
        public Dictionary<string, string> UserPaths { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public static class ConfigLoader
    {
        // 1. Biến lưu trạng thái User toàn cục
        public static string CurrentUser { get; set; } = string.Empty;

        // 2. Cache đường dẫn để tối ưu tốc độ
        private static Dictionary<string, string> _cachedPaths = new(StringComparer.OrdinalIgnoreCase);

        // Kiểm tra tiến trình OneDrive
        public static bool IsOneDriveRunning()
        {
            return Process.GetProcessesByName("OneDrive").Any();
        }

        // 3. Khởi tạo cấu hình (Gọi trong App.xaml.cs)
        public static void Initialize()
        {
            // 1. Thử tìm trong thư mục cài đặt của gói ứng dụng
            string filePath = Path.Combine(Package.Current.InstalledLocation.Path, "config.json");

            // 2. Nếu không thấy, thử tìm ở thư mục chứa file .exe (Dùng khi chạy Debug)
            if (!File.Exists(filePath))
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

                if (config?.UserPaths != null)
                {
                    _cachedPaths = config.UserPaths;
                    Debug.WriteLine($"[INFO] Load cấu hình thành công với {_cachedPaths.Count} user.");
                }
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

        // 6. Hàm kiểm tra hợp lệ: Tồn tại trong JSON VÀ tồn tại thư mục trên ổ đĩa
        public static bool IsUserPathValid(string username)
        {
            string? path = GetPathForUser(username);
            return !string.IsNullOrEmpty(path) && Directory.Exists(path);
        }
    }
}