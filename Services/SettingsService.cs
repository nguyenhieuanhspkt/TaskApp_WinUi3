using System;
using System.Collections.Generic;
using System.Text.Json;
using Windows.Storage;
using Windows.Security.Credentials;

namespace TaskApp_WinUI3.Services
{
    public class AdminSettings
    {
        public string TenantId { get; set; } = string.Empty;
        public string ClientId { get; set; } = string.Empty;
        public string DriveId { get; set; } = string.Empty;
        public string RootFolderId { get; set; } = string.Empty;
    }

    public class UserSettings
    {
        public string UserEmail { get; set; } = string.Empty;
        public string LocalRootPath { get; set; } = string.Empty;
    }

    public static class SettingsService
    {
        private const string CredentialResource = "TaskApp_WinUI3_GraphAPI";
        private const string CredentialUser = "ClientSecret";

        // Keys for ApplicationData.Current.LocalSettings
        private const string KeyTenantId = "TenantId";
        private const string KeyClientId = "ClientId";
        private const string KeyDriveId = "DriveId";
        private const string KeyRootFolderId = "RootFolderId";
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
            LocalSettings.Values[KeyUserEmail] = user.UserEmail;
            LocalSettings.Values[KeyLocalRootPath] = user.LocalRootPath;
        }

        /// <summary>
        /// Tải toàn bộ cấu hình Admin & User từ LocalSettings
        /// </summary>
        public static (AdminSettings admin, UserSettings user) LoadSettings()
        {
            var admin = new AdminSettings
            {
                TenantId = LocalSettings.Values[KeyTenantId] as string ?? string.Empty,
                ClientId = LocalSettings.Values[KeyClientId] as string ?? string.Empty,
                DriveId = LocalSettings.Values[KeyDriveId] as string ?? string.Empty,
                RootFolderId = LocalSettings.Values[KeyRootFolderId] as string ?? string.Empty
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

        /// <summary>
        /// Lưu cache Access Token
        /// </summary>
        public static void SaveTokenCache(string token, DateTime expiry)
        {
            LocalSettings.Values[KeyTokenCache] = token;
            LocalSettings.Values[KeyTokenExpiry] = expiry.ToString("o"); // Định dạng ISO 8601
        }

        /// <summary>
        /// Lấy Access Token từ cache nếu còn hạn sử dụng
        /// </summary>
        public static string GetCachedToken()
        {
            string? token = LocalSettings.Values[KeyTokenCache] as string;
            string? expiryStr = LocalSettings.Values[KeyTokenExpiry] as string;

            if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(expiryStr))
            {
                return string.Empty;
            }

            if (DateTime.TryParse(expiryStr, out DateTime expiry))
            {
                // Thêm thời gian đệm an toàn là 5 phút
                if (DateTime.Now.AddMinutes(5) < expiry)
                {
                    return token;
                }
            }

            return string.Empty;
        }

        /// <summary>
        /// Xóa cache Access Token
        /// </summary>
        public static void ClearTokenCache()
        {
            LocalSettings.Values.Remove(KeyTokenCache);
            LocalSettings.Values.Remove(KeyTokenExpiry);
        }

        /// <summary>
        /// Lưu map thư mục quét được sang chuỗi JSON trong LocalSettings
        /// </summary>
        public static void SaveScannedFolders(Dictionary<string, string> folderPaths)
        {
            try
            {
                string json = JsonSerializer.Serialize(folderPaths);
                LocalSettings.Values[KeyScannedFolders] = json;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SettingsService] Lỗi serialize thư mục: {ex.Message}");
            }
        }

        /// <summary>
        /// Lấy map thư mục đã quét
        /// </summary>
        public static Dictionary<string, string> GetScannedFolders()
        {
            try
            {
                string? json = LocalSettings.Values[KeyScannedFolders] as string;
                if (!string.IsNullOrEmpty(json))
                {
                    var result = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                    return result ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SettingsService] Lỗi deserialize thư mục: {ex.Message}");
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
