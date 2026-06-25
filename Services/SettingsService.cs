using System;
using System.Collections.Generic;
using System.IO;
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
        private const string KeyTokenCache = "TokenCache";
        private const string KeyTokenExpiry = "TokenExpiry";
        private const string KeyScannedFolders = "ScannedFolders";

        private static readonly ApplicationDataContainer LocalSettings = ApplicationData.Current.LocalSettings;

        /// <summary>
        /// Lưu cấu hình Admin & User vào LocalSettings
        /// </summary>
        public static void SaveSettings(AdminSettings admin, UserSettings user)
        {
            LocalSettings.Values[KeyTenantId] = admin.TenantId;
            LocalSettings.Values[KeyClientId] = admin.ClientId;
            LocalSettings.Values[KeyDriveId] = admin.DriveId;
            LocalSettings.Values[KeyRootFolderId] = admin.RootFolderId;
            LocalSettings.Values[KeyFolderUrl] = admin.FolderUrl;
            LocalSettings.Values[KeySiteId] = admin.SiteId;
            LocalSettings.Values[KeyListId] = admin.ListId;
            LocalSettings.Values[KeyListName] = admin.ListName;
            LocalSettings.Values[KeyUserEmail] = user.UserEmail;
            LocalSettings.Values[KeyLocalRootPath] = user.LocalRootPath;
        }

        /// <summary>
        /// Tải toàn bộ cấu hình Admin & User từ LocalSettings
        /// </summary>
        public static (AdminSettings admin, UserSettings user) LoadSettings()
        {
            string savedTenantId = LocalSettings.Values[KeyTenantId] as string ?? string.Empty;
            var admin = new AdminSettings
            {
                TenantId = string.IsNullOrEmpty(savedTenantId) ? DefaultTenantId : savedTenantId,
                ClientId = string.IsNullOrEmpty(LocalSettings.Values[KeyClientId] as string) ? DefaultClientId : (LocalSettings.Values[KeyClientId] as string ?? DefaultClientId),
                DriveId = LocalSettings.Values[KeyDriveId] as string ?? string.Empty,
                RootFolderId = LocalSettings.Values[KeyRootFolderId] as string ?? string.Empty,
                FolderUrl = LocalSettings.Values[KeyFolderUrl] as string ?? string.Empty,
                SiteId = LocalSettings.Values[KeySiteId] as string ?? string.Empty,
                ListId = LocalSettings.Values[KeyListId] as string ?? string.Empty,
                ListName = LocalSettings.Values[KeyListName] as string ?? "TaskApp_Database"
            };

            var user = new UserSettings
            {
                UserEmail = LocalSettings.Values[KeyUserEmail] as string ?? string.Empty,
                LocalRootPath = LocalSettings.Values[KeyLocalRootPath] as string ?? string.Empty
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

        private static readonly string ScannedFoldersFilePath = Path.Combine(ApplicationData.Current.LocalFolder.Path, "scanned_folders.json");
        private static readonly string TokenCacheFilePath = Path.Combine(ApplicationData.Current.LocalFolder.Path, "token_cache.json");

        private static string _memoryToken = string.Empty;
        private static DateTime _memoryTokenExpiry = DateTime.MinValue;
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
    }
}
