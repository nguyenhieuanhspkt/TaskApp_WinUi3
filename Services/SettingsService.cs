using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Windows.Storage;
using Windows.Security.Credentials;

namespace TaskApp_WinUI3.Services
{
    public class AdminSettings
    {
        public string TenantId { get; set; } = SettingsService.DefaultTenantId;
        public string ClientId { get; set; } = SettingsService.DefaultClientId;
        public string DriveId { get; set; } = string.Empty;
        public string RootFolderId { get; set; } = string.Empty;
        public string FolderUrl { get; set; } = string.Empty;
        public string SiteId { get; set; } = string.Empty;
        public string ListId { get; set; } = string.Empty;
        public string ListName { get; set; } = "TaskApp_Database";
    }

    public class UserSettings
    {
        public string UserEmail { get; set; } = string.Empty;
        public string LocalRootPath { get; set; } = string.Empty;
        public string PrivateRootPath { get; set; } = string.Empty;
        public int DefaultDeadlineDuToan { get; set; } = 2;
        public int DefaultDeadlineKhac { get; set; } = 3;
        public bool EmailTaskIsPrivate { get; set; } = false;
        public bool DefaultTaskIsPrivate { get; set; } = true;
    }

    public static class SettingsService
    {
        public const string DefaultTenantId = "ef04341b-43f5-4419-b8e5-e2fb0723fbc2";
        public const string DefaultClientId = "6fd72685-9d0c-4d00-8795-6fab9210f094";
        private const string CredentialResource = "TaskApp_WinUI3_GraphAPI";
        private const string CredentialUser = "ClientSecret";

        // Keys for ApplicationData.Current.LocalSettings
        private const string KeyTenantId = "TenantId";
        private const string KeyClientId = "ClientId";
        private const string KeyDriveId = "DriveId";
        private const string KeyRootFolderId = "RootFolderId";
        private const string KeyFolderUrl = "FolderUrl";
        private const string KeySiteId = "SiteId";
        private const string KeyListId = "ListId";
        private const string KeyListName = "ListName";
        private const string KeyUserEmail = "UserEmail";
        private const string KeyLocalRootPath = "LocalRootPath";
        private const string KeyPrivateRootPath = "PrivateRootPath";
        private const string KeyDefaultDeadlineDuToan = "DefaultDeadlineDuToan";
        private const string KeyDefaultDeadlineKhac = "DefaultDeadlineKhac";
        private const string KeyEmailTaskIsPrivate = "EmailTaskIsPrivate";
        private const string KeyDefaultTaskIsPrivate = "DefaultTaskIsPrivate";
        private const string KeyTokenCache = "TokenCache";
        private const string KeyTokenExpiry = "TokenExpiry";
        private const string KeyAdminTokenCache = "AdminTokenCache";
        private const string KeyAdminTokenExpiry = "AdminTokenExpiry";
        private const string KeyScannedFolders = "ScannedFolders";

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

        private static string GetLocalFolder()
        {
            if (IsPackaged)
                return ApplicationData.Current.LocalFolder.Path;

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string path = Path.Combine(localAppData, "TaskApp_WinUI3");
            if (!Directory.Exists(path))
                Directory.CreateDirectory(path);
            return path;
        }

        private static readonly string UnpackagedSettingsFilePath = Path.Combine(GetLocalFolder(), "local_settings.json");

        private static Dictionary<string, string> _unpackagedSettingsCache = new(StringComparer.OrdinalIgnoreCase);
        private static bool _settingsLoaded = false;

        private static void LoadUnpackagedSettings()
        {
            if (_settingsLoaded) return;
            _settingsLoaded = true;
            try
            {
                if (File.Exists(UnpackagedSettingsFilePath))
                {
                    string json = File.ReadAllText(UnpackagedSettingsFilePath);
                    var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                    if (dict != null)
                    {
                        _unpackagedSettingsCache = new Dictionary<string, string>(dict, StringComparer.OrdinalIgnoreCase);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SettingsService] Lỗi đọc local settings: {ex.Message}");
            }
        }

        private static void SaveUnpackagedSettings()
        {
            try
            {
                string json = JsonSerializer.Serialize(_unpackagedSettingsCache);
                File.WriteAllText(UnpackagedSettingsFilePath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SettingsService] Lỗi ghi local settings: {ex.Message}");
            }
        }

        internal static string GetSettingString(string key)
        {
            if (IsPackaged)
                return ApplicationData.Current.LocalSettings.Values[key] as string ?? string.Empty;

            LoadUnpackagedSettings();
            _unpackagedSettingsCache.TryGetValue(key, out string? value);
            return value ?? string.Empty;
        }

        internal static void SetSettingString(string key, string value, bool saveImmediately = true)
        {
            if (IsPackaged)
            {
                ApplicationData.Current.LocalSettings.Values[key] = value;
                return;
            }

            LoadUnpackagedSettings();
            _unpackagedSettingsCache[key] = value;
            if (saveImmediately)
                SaveUnpackagedSettings();
        }

        /// <summary>
        /// Lưu cấu hình Admin & User vào LocalSettings
        /// </summary>
        public static void SaveSettings(AdminSettings admin, UserSettings user)
        {
            SetSettingString(KeyTenantId, admin.TenantId, saveImmediately: false);
            SetSettingString(KeyClientId, admin.ClientId, saveImmediately: false);
            SetSettingString(KeyDriveId, admin.DriveId, saveImmediately: false);
            SetSettingString(KeyRootFolderId, admin.RootFolderId, saveImmediately: false);
            SetSettingString(KeyFolderUrl, admin.FolderUrl, saveImmediately: false);
            SetSettingString(KeySiteId, admin.SiteId, saveImmediately: false);
            SetSettingString(KeyListId, admin.ListId, saveImmediately: false);
            SetSettingString(KeyListName, admin.ListName, saveImmediately: false);
            SetSettingString(KeyUserEmail, user.UserEmail, saveImmediately: false);
            SetSettingString(KeyLocalRootPath, user.LocalRootPath, saveImmediately: false);
            SetSettingString(KeyPrivateRootPath, user.PrivateRootPath, saveImmediately: false);
            SetSettingString(KeyDefaultDeadlineDuToan, user.DefaultDeadlineDuToan.ToString(), saveImmediately: false);
            SetSettingString(KeyDefaultDeadlineKhac, user.DefaultDeadlineKhac.ToString(), saveImmediately: false);
            SetSettingString(KeyEmailTaskIsPrivate, user.EmailTaskIsPrivate.ToString(), saveImmediately: false);
            SetSettingString(KeyDefaultTaskIsPrivate, user.DefaultTaskIsPrivate.ToString(), saveImmediately: false);
            SaveUnpackagedSettings();
        }

        /// <summary>
        /// Tải toàn bộ cấu hình Admin & User từ LocalSettings
        /// </summary>
        public static (AdminSettings admin, UserSettings user) LoadSettings()
        {
            string savedTenantId = GetSettingString(KeyTenantId);
            var admin = new AdminSettings
            {
                TenantId = string.IsNullOrEmpty(savedTenantId) ? DefaultTenantId : savedTenantId,
                ClientId = string.IsNullOrEmpty(GetSettingString(KeyClientId)) ? DefaultClientId : GetSettingString(KeyClientId),
                DriveId = GetSettingString(KeyDriveId),
                RootFolderId = GetSettingString(KeyRootFolderId),
                FolderUrl = GetSettingString(KeyFolderUrl),
                SiteId = GetSettingString(KeySiteId),
                ListId = GetSettingString(KeyListId),
                ListName = string.IsNullOrEmpty(GetSettingString(KeyListName)) ? "TaskApp_Database" : GetSettingString(KeyListName)
            };

            int TryParseInt(string s, int fallback) =>
                int.TryParse(s, out var val) ? val : fallback;

            var user = new UserSettings
            {
                UserEmail = GetSettingString(KeyUserEmail),
                LocalRootPath = GetSettingString(KeyLocalRootPath),
                PrivateRootPath = GetSettingString(KeyPrivateRootPath),
                DefaultDeadlineDuToan = TryParseInt(GetSettingString(KeyDefaultDeadlineDuToan), 2),
                DefaultDeadlineKhac = TryParseInt(GetSettingString(KeyDefaultDeadlineKhac), 3),
                EmailTaskIsPrivate = bool.TryParse(GetSettingString(KeyEmailTaskIsPrivate), out var e) && e,
                DefaultTaskIsPrivate = bool.TryParse(GetSettingString(KeyDefaultTaskIsPrivate), out var d) && d
            };

            return (admin, user);
        }

        /// <summary>
        /// Lưu Client Secret an toàn qua CredentialLocker
        /// </summary>
        public static void SaveClientSecret(string secret)
        {
            try
            {
                var locker = new PasswordVault();
                
                // Xóa credential cũ nếu tồn tại
                try
                {
                    var oldCred = locker.Retrieve(CredentialResource, CredentialUser);
                    if (oldCred != null)
                    {
                        locker.Remove(oldCred);
                    }
                }
                catch { }

                if (!string.IsNullOrEmpty(secret))
                {
                    var cred = new PasswordCredential(CredentialResource, CredentialUser, secret);
                    locker.Add(cred);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SettingsService] Lỗi lưu Client Secret vào PasswordVault: {ex.Message}");
            }
        }

        /// <summary>
        /// Đọc Client Secret từ PasswordVault
        /// </summary>
        public static string GetClientSecret()
        {
            try
            {
                var locker = new PasswordVault();
                var cred = locker.Retrieve(CredentialResource, CredentialUser);
                if (cred != null)
                {
                    cred.RetrievePassword();
                    return cred.Password;
                }
            }
            catch { }
            return string.Empty;
        }

        private static readonly string ScannedFoldersFilePath = Path.Combine(GetLocalFolder(), "scanned_folders.json");
        private static readonly string TokenCacheFilePath = Path.Combine(GetLocalFolder(), "token_cache.json");
        private static readonly string AdminTokenCacheFilePath = Path.Combine(GetLocalFolder(), "admin_token_cache.json");

        private static string _memoryToken = string.Empty;
        private static DateTime _memoryTokenExpiry = DateTime.MinValue;
        private static string _memoryAdminToken = string.Empty;
        private static DateTime _memoryAdminTokenExpiry = DateTime.MinValue;
        private static Dictionary<string, string>? _memoryFolders = null;

        /// <summary>
        /// Lưu cache Access Token (Ghi ra file tránh giới hạn 8KB của LocalSettings)
        /// </summary>
        public static void SaveTokenCache(string token, DateTime expiry)
        {
            _memoryToken = token;
            _memoryTokenExpiry = expiry;

            try
            {
                var data = new { Token = token, Expiry = expiry.ToString("o") };
                string json = JsonSerializer.Serialize(data);
                File.WriteAllText(TokenCacheFilePath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SettingsService] Lỗi lưu Token Cache vào file: {ex.Message}");
            }
        }

        /// <summary>
        /// Lấy Access Token từ cache nếu còn hạn sử dụng
        /// </summary>
        public static string GetCachedToken()
        {
            // 1. Lấy từ memory cache trước
            if (!string.IsNullOrEmpty(_memoryToken) && DateTime.Now.AddMinutes(5) < _memoryTokenExpiry)
            {
                return _memoryToken;
            }

            // 2. Đọc từ file
            try
            {
                if (File.Exists(TokenCacheFilePath))
                {
                    string json = File.ReadAllText(TokenCacheFilePath);
                    using var doc = JsonDocument.Parse(json);
                    var root = doc.RootElement;
                    string token = root.GetProperty("Token").GetString() ?? string.Empty;
                    string expiryStr = root.GetProperty("Expiry").GetString() ?? string.Empty;

                    if (!string.IsNullOrEmpty(token) && !string.IsNullOrEmpty(expiryStr))
                    {
                        if (DateTime.TryParse(expiryStr, out DateTime expiry))
                        {
                            if (DateTime.Now.AddMinutes(5) < expiry)
                            {
                                _memoryToken = token;
                                _memoryTokenExpiry = expiry;
                                return token;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SettingsService] Lỗi đọc Token Cache từ file: {ex.Message}");
            }

            return string.Empty;
        }

        /// <summary>
        /// Xóa cache Access Token
        /// </summary>
        public static void ClearTokenCache()
        {
            _memoryToken = string.Empty;
            _memoryTokenExpiry = DateTime.MinValue;

            try
            {
                if (File.Exists(TokenCacheFilePath))
                {
                    File.Delete(TokenCacheFilePath);
                }
            }
            catch { }
        }

        /// <summary>
        /// Lưu cache Admin Access Token (riêng, dùng cho proxy tạo folder Cloud)
        /// </summary>
        public static void SaveAdminTokenCache(string token, DateTime expiry)
        {
            _memoryAdminToken = token;
            _memoryAdminTokenExpiry = expiry;

            try
            {
                var data = new { Token = token, Expiry = expiry.ToString("o") };
                string json = JsonSerializer.Serialize(data);
                File.WriteAllText(AdminTokenCacheFilePath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SettingsService] Lỗi lưu Admin Token Cache: {ex.Message}");
            }
        }

        /// <summary>
        /// Lấy Admin Access Token từ cache nếu còn hạn
        /// </summary>
        public static string GetAdminCachedToken()
        {
            if (!string.IsNullOrEmpty(_memoryAdminToken) && DateTime.Now.AddMinutes(5) < _memoryAdminTokenExpiry)
            {
                return _memoryAdminToken;
            }

            try
            {
                if (File.Exists(AdminTokenCacheFilePath))
                {
                    string json = File.ReadAllText(AdminTokenCacheFilePath);
                    using var doc = JsonDocument.Parse(json);
                    var root = doc.RootElement;
                    string token = root.GetProperty("Token").GetString() ?? string.Empty;
                    string expiryStr = root.GetProperty("Expiry").GetString() ?? string.Empty;

                    if (!string.IsNullOrEmpty(token) && !string.IsNullOrEmpty(expiryStr))
                    {
                        if (DateTime.TryParse(expiryStr, out DateTime expiry))
                        {
                            if (DateTime.Now.AddMinutes(5) < expiry)
                            {
                                _memoryAdminToken = token;
                                _memoryAdminTokenExpiry = expiry;
                                return token;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SettingsService] Lỗi đọc Admin Token Cache: {ex.Message}");
            }

            return string.Empty;
        }

        /// <summary>
        /// Xóa cache Admin Access Token
        /// </summary>
        public static void ClearAdminTokenCache()
        {
            _memoryAdminToken = string.Empty;
            _memoryAdminTokenExpiry = DateTime.MinValue;

            try
            {
                if (File.Exists(AdminTokenCacheFilePath))
                {
                    File.Delete(AdminTokenCacheFilePath);
                }
            }
            catch { }
        }

        /// <summary>
        /// Lưu map thư mục quét được sang tệp JSON trong thư mục cục bộ (tránh giới hạn 8KB của LocalSettings)
        /// </summary>
        public static void SaveScannedFolders(Dictionary<string, string> folderPaths)
        {
            _memoryFolders = folderPaths;

            try
            {
                string json = JsonSerializer.Serialize(folderPaths);
                File.WriteAllText(ScannedFoldersFilePath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SettingsService] Lỗi ghi thư mục ra file: {ex.Message}");
            }
        }

        /// <summary>
        /// Lấy map thư mục đã quét từ file
        /// </summary>
        public static Dictionary<string, string> GetScannedFolders()
        {
            // 1. Thử lấy từ bộ nhớ tạm trước
            if (_memoryFolders != null)
            {
                return _memoryFolders;
            }

            // 2. Thử đọc từ file
            try
            {
                if (File.Exists(ScannedFoldersFilePath))
                {
                    string json = File.ReadAllText(ScannedFoldersFilePath);
                    var result = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                    if (result != null)
                    {
                        _memoryFolders = result;
                        return result;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SettingsService] Lỗi đọc thư mục từ file: {ex.Message}");
            }
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Lấy đường dẫn calculated cho thư mục
        /// </summary>
        public static string GetCalculatedPath(string folderName)
        {
            if (string.IsNullOrEmpty(folderName)) return string.Empty;

            var folders = GetScannedFolders();
            if (folders.TryGetValue(folderName, out string? path))
            {
                return path;
            }
            return string.Empty;
        }

        public static int GetDefaultDeadlineDays(string category)
        {
            var settings = LoadSettings();
            return category switch
            {
                "du_toan" => settings.user.DefaultDeadlineDuToan,
                _ => settings.user.DefaultDeadlineKhac
            };
        }
    }
}
