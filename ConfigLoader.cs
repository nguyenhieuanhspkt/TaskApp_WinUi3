using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Diagnostics;
using System.Linq;
using Windows.ApplicationModel;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace TaskApp_WinUI3.Helpers
{
    // Dùng để map cấu trúc JSON
    public class ConfigData
    {
        public string SharedFolderUrl { get; set; } = string.Empty;
        public string TenantId { get; set; } = string.Empty;
        public string ClientId { get; set; } = string.Empty;
        public string PrivateFolderUrl { get; set; } = string.Empty;
        public string AnchorIp { get; set; } = string.Empty;
        public int ApiPort { get; set; } = 0;
        public bool FollowTauriWorkspaceConfig { get; set; } = true;
        public string NasSharePath { get; set; } = string.Empty;
        public string NasBackupPath { get; set; } = string.Empty;
        public Dictionary<string, string> UserPaths { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> UserEmails { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> UserPrivateNames { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> UserPrivatePaths { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> UserDisplayNames { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> UserInitials { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> FolderSuffixes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> UserColors { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public string EwsUrl { get; set; } = "https://vinhtan4tpp.evn.vn/EWS/Exchange.asmx";
        public string EwsManagerEmails { get; set; } = "hoangbh@vinhtan4tpp.evn.vn";
        public string EwsEmail { get; set; } = string.Empty;
        public string EwsPass { get; set; } = string.Empty;
        public string EwsFolder { get; set; } = string.Empty;
    }

    public static class ConfigLoader
    {
        // 1. Biến lưu trạng thái User toàn cục
        public static string CurrentUser { get; set; } = string.Empty;

        // 2. Cấu hình MSAL/Graph API toàn cục
        public static string SharedFolderUrl { get; private set; } = string.Empty;
        public static string PrivateFolderUrl { get; private set; } = string.Empty;
        public static string TenantId { get; private set; } = string.Empty;
        public static string ClientId { get; private set; } = string.Empty;

        // 2b. Cấu hình LAN Anchor Protocol
        public static string AnchorIp { get; set; } = "10.156.42.201";
        public static int ApiPort { get; set; } = 9876;

        // 2b'. NAS & đồng bộ cấu hình theo TaskApp_Tauri
        public static bool FollowTauriWorkspaceConfig { get; set; } = true;
        public static string NasSharePath { get; set; } = string.Empty;
        public static string NasBackupPath { get; set; } = string.Empty;
        public static string TauriWorkspaceSource { get; private set; } = string.Empty;

        // 2c. Cấu hình EWS (Exchange Web Services)
        public static string EwsUrl { get; set; } = "https://vinhtan4tpp.evn.vn/EWS/Exchange.asmx";
        public static string EwsManagerEmails { get; set; } = "hoangbh@vinhtan4tpp.evn.vn";
        public static string EwsEmail { get; set; } = string.Empty;
        public static string EwsPass { get; set; } = string.Empty;
        public static string EwsFolder { get; set; } = string.Empty;

        // 3. Cache đường dẫn để tối ưu tốc độ
        private static Dictionary<string, string> _cachedPaths = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _cachedEmails = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _cachedPrivateNames = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _cachedPrivatePaths = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _cachedDisplayNames = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _cachedInitials = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _cachedFolderSuffixes = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _cachedUserColors = new(StringComparer.OrdinalIgnoreCase);

        private const int APPMODEL_ERROR_NO_PACKAGE = 15700;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int GetCurrentPackageFullName(ref uint packageFullNameLength, StringBuilder? packageFullName);

        private static bool? _isPackaged;
        private static bool IsPackaged
        {
            get
            {
                if (!_isPackaged.HasValue)
                {
                    uint length = 0;
                    int result = GetCurrentPackageFullName(ref length, null);
                    _isPackaged = (result != APPMODEL_ERROR_NO_PACKAGE);
                }
                return _isPackaged.Value;
            }
        }

        private static string? _configFilePath;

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
            if (IsPackaged)
            {
                filePath = Path.Combine(Package.Current.InstalledLocation.Path, "config.json");
            }

            // 2. Nếu không thấy, thử tìm ở thư mục chứa file .exe (Dùng khi chạy Debug/Unpackaged)
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                filePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
            }

            // 3. Nếu vẫn không thấy, leo lên thư mục cha để tìm (VS build ra bin\x64\..., CLI ra bin\...)
            if (!File.Exists(filePath))
            {
                var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
                for (int i = 0; i < 5 && dir != null; i++)
                {
                    dir = dir.Parent;
                    if (dir != null)
                    {
                        string candidate = Path.Combine(dir.FullName, "config.json");
                        if (File.Exists(candidate))
                        {
                            filePath = candidate;
                            break;
                        }
                    }
                }
            }

            // 4. Nếu vẫn không thấy, log lỗi
            if (!File.Exists(filePath))
            {
                Debug.WriteLine($"[ERROR] Không tìm thấy file config.json tại cả 2 vị trí:");
                Debug.WriteLine($"  - {Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json")}");
                Debug.WriteLine($"  - (tìm cha 5 cấp cũng không thấy)");
                return;
            }

            _configFilePath = filePath;

            // 4. Đọc và phân tích file
            try
            {
                LoadFromFile(filePath);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ERROR] Lỗi đọc cấu hình: {ex.Message}");
            }
        }

        private static void LoadFromFile(string filePath)
        {
            string jsonString = File.ReadAllText(filePath);
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var config = JsonSerializer.Deserialize<ConfigData>(jsonString, options);

            if (config != null)
            {
                if (!string.IsNullOrEmpty(config.SharedFolderUrl))
                    SharedFolderUrl = config.SharedFolderUrl;
                if (!string.IsNullOrEmpty(config.PrivateFolderUrl))
                    PrivateFolderUrl = config.PrivateFolderUrl;
                if (!string.IsNullOrEmpty(config.TenantId))
                    TenantId = config.TenantId;
                if (!string.IsNullOrEmpty(config.ClientId))
                    ClientId = config.ClientId;
                if (!string.IsNullOrEmpty(config.AnchorIp))
                    AnchorIp = config.AnchorIp;
                if (config.ApiPort > 0)
                    ApiPort = config.ApiPort;
                FollowTauriWorkspaceConfig = config.FollowTauriWorkspaceConfig;
                NasSharePath = config.NasSharePath ?? string.Empty;
                NasBackupPath = config.NasBackupPath ?? string.Empty;
                if (config.UserPaths != null)
                    _cachedPaths = config.UserPaths;
                if (config.UserEmails != null)
                    _cachedEmails = config.UserEmails;
                if (config.UserPrivateNames != null)
                    _cachedPrivateNames = config.UserPrivateNames;
                if (config.UserPrivatePaths != null)
                    _cachedPrivatePaths = config.UserPrivatePaths;
                if (config.UserDisplayNames != null)
                    _cachedDisplayNames = config.UserDisplayNames;
                if (config.UserInitials != null)
                    _cachedInitials = config.UserInitials;
                if (config.FolderSuffixes != null)
                    _cachedFolderSuffixes = config.FolderSuffixes;
                if (config.UserColors != null)
                    _cachedUserColors = config.UserColors;
                if (!string.IsNullOrEmpty(config.EwsUrl))
                    EwsUrl = config.EwsUrl;
                if (!string.IsNullOrEmpty(config.EwsManagerEmails))
                    EwsManagerEmails = config.EwsManagerEmails;
                EwsEmail = config.EwsEmail ?? string.Empty;
                try
                {
                    EwsPass = TauriCryptoHelper.DecryptPassword(config.EwsPass ?? string.Empty);
                }
                catch
                {
                    EwsPass = config.EwsPass ?? string.Empty;
                }
                EwsFolder = config.EwsFolder ?? string.Empty;
            }

            if (FollowTauriWorkspaceConfig)
            {
                SyncFromTauriWorkspaceConfig();
            }

            Debug.WriteLine($"[INFO] Load cấu hình thành công với {_cachedPaths.Count} user. NAS: {NasSharePath} (Tauri: {TauriWorkspaceSource})");
        }

        /// <summary>
        /// Tự động kế thừa cấu hình dùng chung từ TaskApp_Tauri (<c>workspace_config.dpapi</c> / <c>workspace_config.json</c>
        /// và <c>app_config.json</c>) để chạy ngay từ repo mà không cần sửa thủ công <c>config.json</c>.
        /// </summary>
        public static void SyncFromTauriWorkspaceConfig()
        {
            try
            {
                var tauriApp = TauriCryptoHelper.TryLoadTauriAppConfig();
                if (tauriApp != null && !string.IsNullOrWhiteSpace(tauriApp.RootFolder) && Directory.Exists(tauriApp.RootFolder))
                {
                    string userKey = !string.IsNullOrWhiteSpace(CurrentUser)
                        ? CurrentUser
                        : (tauriApp.SelectedUser ?? string.Empty);
                    if (!string.IsNullOrWhiteSpace(userKey) &&
                        (!_cachedPaths.TryGetValue(userKey, out var existingPath) || !Directory.Exists(existingPath)))
                    {
                        _cachedPaths[userKey] = tauriApp.RootFolder.Trim();
                    }
                }

                string? oneDriveHint = tauriApp?.RootFolder;
                if (string.IsNullOrWhiteSpace(oneDriveHint))
                    oneDriveHint = GetPathForCurrentUser();

                var (ws, source) = TauriCryptoHelper.TryLoadTauriWorkspaceConfig(NasSharePath, oneDriveHint);
                if (ws == null)
                {
                    TauriWorkspaceSource = string.Empty;
                    return;
                }

                TauriWorkspaceSource = source;
                Debug.WriteLine($"[ConfigLoader] Đã đồng bộ cấu hình từ TaskApp_Tauri ({source}, rev {ws.ConfigRevision})");

                // 1. NAS Share Path (ưu tiên giá trị trong config.json nếu user đã chủ động ghi đè)
                if (string.IsNullOrWhiteSpace(NasSharePath) && !string.IsNullOrWhiteSpace(ws.LanServer?.SharePath))
                {
                    NasSharePath = ws.LanServer.SharePath.Trim();
                }

                // 2. EWS URL nội bộ
                if (!string.IsNullOrWhiteSpace(ws.InternalEndpoints?.EwsUrl))
                {
                    EwsUrl = ws.InternalEndpoints.EwsUrl.Trim();
                }

                // 3. Danh sách thành viên từ Tauri (bổ sung nếu thiếu trong config.json)
                if (ws.TeamMembers != null)
                {
                    foreach (var m in ws.TeamMembers)
                    {
                        if (string.IsNullOrWhiteSpace(m.Key)) continue;
                        string key = m.Key.Trim().ToLowerInvariant();
                        if (!string.IsNullOrWhiteSpace(m.FullName) && !_cachedDisplayNames.ContainsKey(key))
                            _cachedDisplayNames[key] = m.FullName.Trim();
                        if (!_cachedInitials.ContainsKey(key) && !string.IsNullOrWhiteSpace(m.FullName))
                        {
                            var parts = m.FullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                            _cachedInitials[key] = parts.Length >= 2
                                ? $"{parts[^2][0]}{parts[^1][0]}".ToUpperInvariant()
                                : parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant();
                        }
                        if (!string.IsNullOrWhiteSpace(m.DomainUser) && !_cachedEmails.ContainsKey(key))
                        {
                            string email = m.DomainUser.Contains('@')
                                ? m.DomainUser.Trim()
                                : $"{m.DomainUser.Trim()}.vinhtan4tpp@evn.com.vn";
                            _cachedEmails[key] = email;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ConfigLoader] Lỗi đồng bộ từ TaskApp_Tauri: {ex.Message}");
            }
        }

        // 4. Lấy đường dẫn cho CurrentUser
        public static string? GetPathForCurrentUser()
        {
            if (!string.IsNullOrEmpty(CurrentUser) && _cachedPaths.TryGetValue(CurrentUser, out string? path) && !string.IsNullOrEmpty(path))
                return path;

            var tauriApp = TauriCryptoHelper.TryLoadTauriAppConfig();
            if (tauriApp != null && !string.IsNullOrWhiteSpace(tauriApp.RootFolder) && Directory.Exists(tauriApp.RootFolder))
                return tauriApp.RootFolder.Trim();

            return null;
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

        public static System.Collections.Generic.IReadOnlyCollection<string> AllPrivateNames => _cachedPrivateNames.Values;

        // 8. Lấy Private Folder Name cho một User cụ thể (VD: "Kietnht" → "Kiệt")
        public static string? GetPrivateNameForUser(string username)
        {
            if (string.IsNullOrEmpty(username)) return null;
            _cachedPrivateNames.TryGetValue(username, out string? name);
            return name;
        }

        // 9. Lấy Private Path (relative từ drive root) cho một User
        //     VD: "Tệp của Bùi Huy Hoàng - Tổ Thẩm định"
        public static string? GetPrivatePathForUser(string username)
        {
            if (string.IsNullOrEmpty(username)) return null;
            _cachedPrivatePaths.TryGetValue(username, out string? path);
            return string.IsNullOrEmpty(path) ? null : path;
        }

        // 9b. Kiểm tra user hiện tại có phải owner của Private Root (Hoàng) không
        public static bool IsPrivateRootOwner() =>
            string.Equals(CurrentUser, "hoangbh", StringComparison.OrdinalIgnoreCase);

        // 9c. Xây path private task thống nhất
        //      Owner (Hoàng): {privateRoot}/{privateName}/Năm {year}/{folder}
        //      User khác:     {privateRoot}/Năm {year}/{folder}
        public static string? BuildPrivateTaskPath(string? privateRoot, int year, string folder, string? targetUser)
        {
            if (string.IsNullOrEmpty(privateRoot)) return null;
            if (IsPrivateRootOwner() && !string.IsNullOrEmpty(targetUser))
            {
                string? privateName = GetPrivateNameForUser(targetUser);
                if (string.IsNullOrEmpty(privateName)) return null;
                return Path.Combine(privateRoot, privateName, $"Năm {year}", folder);
            }
            return Path.Combine(privateRoot, $"Năm {year}", folder);
        }

        // 10. Lấy tên hiển thị đầy đủ cho user (VD: "Kietnht" → "Nguyễn Huỳnh Tuấn Kiệt")
        public static string? GetDisplayNameForUser(string username)
        {
            if (string.IsNullOrEmpty(username)) return null;
            _cachedDisplayNames.TryGetValue(username, out string? name);
            return name;
        }

        // 11. Lấy chữ cái đầu cho user (VD: "Kietnht" → "NK")
        public static string? GetInitialsForUser(string username)
        {
            if (string.IsNullOrEmpty(username)) return null;
            _cachedInitials.TryGetValue(username, out string? initials);
            return initials;
        }

        // 12. Lấy danh sách tất cả username
        public static IEnumerable<string> GetAllUsernames()
        {
            return _cachedEmails.Keys;
        }

        // 12. Lấy folder suffix cho user (VD: "kietnht" → "tuank", "chinvn" → "admins")
        public static string GetFolderSuffix(string username)
        {
            if (string.IsNullOrEmpty(username)) return username;
            if (_cachedFolderSuffixes.TryGetValue(username, out string? suffix) && !string.IsNullOrEmpty(suffix))
                return suffix;
            return username;
        }

        // 13. Lấy màu sắc cho user dạng hex (VD: "#2563EB")
        public static string? GetUserColorHex(string username)
        {
            if (string.IsNullOrEmpty(username)) return null;
            _cachedUserColors.TryGetValue(username, out string? color);
            return color;
        }

        // 14. Lấy SolidColorBrush cho user
        public static SolidColorBrush GetUserColorBrush(string username)
        {
            string? hex = GetUserColorHex(username);
            if (!string.IsNullOrEmpty(hex) && hex.Length == 7 &&
                byte.TryParse(hex[1..3], System.Globalization.NumberStyles.HexNumber, null, out var r) &&
                byte.TryParse(hex[3..5], System.Globalization.NumberStyles.HexNumber, null, out var g) &&
                byte.TryParse(hex[5..7], System.Globalization.NumberStyles.HexNumber, null, out var b))
            {
                return new SolidColorBrush(Color.FromArgb(255, r, g, b));
            }
            return new SolidColorBrush(Color.FromArgb(255, 102, 102, 102));
        }

        // 15. Lấy 6 ký tự đầu MAC address (dùng cho NodeId unique)
        public static string GetMacHash()
        {
            try
            {
                string myIp = GetMyIp();
                var nics = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up
                             && n.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback)
                    .ToList();

                foreach (var nic in nics)
                {
                    var props = nic.GetIPProperties();
                    var addr = props.UnicastAddresses
                        .FirstOrDefault(a => a.Address.ToString() == myIp);
                    if (addr != null)
                    {
                        string mac = nic.GetPhysicalAddress().ToString();
                        return mac.Length >= 6 ? mac[..6] : mac.PadRight(6, '0');
                    }
                }

                if (nics.Count > 0)
                {
                    string mac = nics[0].GetPhysicalAddress().ToString();
                    return mac.Length >= 6 ? mac[..6] : mac.PadRight(6, '0');
                }
            }
            catch { }

            return "000000";
        }

        // 16. Lấy IP LAN của máy hiện tại
        public static string GetMyIp()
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

        public static void SetPrivateFolderUrl(string url)
        {
            PrivateFolderUrl = url ?? "";
        }

        public static void SaveConfig()
        {
            try
            {
                if (string.IsNullOrEmpty(_configFilePath)) return;

                var config = new ConfigData
                {
                    SharedFolderUrl = SharedFolderUrl,
                    PrivateFolderUrl = PrivateFolderUrl,
                    TenantId = TenantId,
                    ClientId = ClientId,
                    FollowTauriWorkspaceConfig = FollowTauriWorkspaceConfig,
                    NasSharePath = NasSharePath,
                    NasBackupPath = NasBackupPath,
                    UserPaths = new Dictionary<string, string>(_cachedPaths, StringComparer.OrdinalIgnoreCase),
                    UserEmails = new Dictionary<string, string>(_cachedEmails, StringComparer.OrdinalIgnoreCase),
                    UserPrivateNames = new Dictionary<string, string>(_cachedPrivateNames, StringComparer.OrdinalIgnoreCase),
                    UserPrivatePaths = new Dictionary<string, string>(_cachedPrivatePaths, StringComparer.OrdinalIgnoreCase),
                    UserDisplayNames = new Dictionary<string, string>(_cachedDisplayNames, StringComparer.OrdinalIgnoreCase),
                    UserInitials = new Dictionary<string, string>(_cachedInitials, StringComparer.OrdinalIgnoreCase),
                    FolderSuffixes = new Dictionary<string, string>(_cachedFolderSuffixes, StringComparer.OrdinalIgnoreCase),
                    UserColors = new Dictionary<string, string>(_cachedUserColors, StringComparer.OrdinalIgnoreCase),
                    EwsUrl = EwsUrl,
                    EwsManagerEmails = EwsManagerEmails,
                    EwsEmail = EwsEmail,
                    EwsPass = TauriCryptoHelper.EncryptPassword(EwsPass),
                    EwsFolder = EwsFolder,
                };

                var options = new JsonSerializerOptions { WriteIndented = true };
                string json = JsonSerializer.Serialize(config, options);
                File.WriteAllText(_configFilePath, json);
                Debug.WriteLine($"[INFO] Đã lưu config.json");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ERROR] Lỗi lưu config.json: {ex.Message}");
            }
        }

        public static void ReloadConfig()
        {
            if (!string.IsNullOrEmpty(_configFilePath) && File.Exists(_configFilePath))
            {
                LoadFromFile(_configFilePath);
            }
        }
    }
}