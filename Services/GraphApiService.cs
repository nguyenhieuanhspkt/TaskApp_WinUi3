using Microsoft.Identity.Client;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Models;
using Windows.Security.Cryptography.DataProtection;
using Windows.Storage.Streams;
using System.Runtime.InteropServices.WindowsRuntime;

namespace TaskApp_WinUI3.Services
{
    public class PermissionInfo
    {
        public string Id { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public string RoleDisplay => Role switch
        {
            "read" => "Đọc",
            "write" => "Ghi",
            _ => Role
        };
    }

    public class GraphApiService
    {
        private readonly HttpClient _httpClient;
        private readonly IntPtr _parentWindowHandle;

        private static readonly string[] Scopes = ["https://graph.microsoft.com/Files.ReadWrite", "https://graph.microsoft.com/User.Read"];

        private static IPublicClientApplication? _app;
        private static string? _currentAuthority;
        public class DriveInfoCache
        {
            public string DriveId { get; set; } = string.Empty;
            public string RootFolderId { get; set; } = string.Empty;
        }

        private static readonly Dictionary<string, DriveInfoCache> _driveCache = new();

        private static readonly string CacheFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TaskApp", "msal_cache.bin");

        private static void BindTokenCache(ITokenCache tokenCache)
        {
            tokenCache.SetBeforeAccess(args =>
            {
                if (File.Exists(CacheFilePath))
                {
                    try
                    {
                        byte[] encryptedData = File.ReadAllBytes(CacheFilePath);
                        if (encryptedData.Length > 0)
                        {
                            var provider = new DataProtectionProvider();
                            IBuffer inputBuffer = encryptedData.AsBuffer();
                            var unprotectedBufferTask = provider.UnprotectAsync(inputBuffer).AsTask();
                            unprotectedBufferTask.Wait();
                            IBuffer unprotectedBuffer = unprotectedBufferTask.Result;
                            byte[] decryptedData = unprotectedBuffer.ToArray();
                            args.TokenCache.DeserializeMsalV3(decryptedData);
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[GraphApiService] Lỗi giải mã token cache: {ex.Message}");
                    }
                }
            });

            tokenCache.SetAfterAccess(args =>
            {
                if (args.HasStateChanged)
                {
                    try
                    {
                        byte[] decryptedData = args.TokenCache.SerializeMsalV3();
                        var provider = new DataProtectionProvider("LOCAL=user");
                        IBuffer inputBuffer = decryptedData.AsBuffer();
                        var protectedBufferTask = provider.ProtectAsync(inputBuffer).AsTask();
                        protectedBufferTask.Wait();
                        IBuffer protectedBuffer = protectedBufferTask.Result;
                        byte[] encryptedData = protectedBuffer.ToArray();

                        string? dir = Path.GetDirectoryName(CacheFilePath);
                        if (!string.IsNullOrEmpty(dir))
                            Directory.CreateDirectory(dir);
                        File.WriteAllBytes(CacheFilePath, encryptedData);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[GraphApiService] Lỗi mã hóa token cache: {ex.Message}");
                    }
                }
            });
        }

        public GraphApiService(IntPtr parentWindowHandle = default)
        {
            _httpClient = new HttpClient();
            _parentWindowHandle = parentWindowHandle;
        }

        private static string GetTokenCacheKey() => $"TokenCache_{ConfigLoader.CurrentUser}";

        private static (string token, DateTime expiry) ReadTokenFromCache()
        {
            string key = GetTokenCacheKey();
            string cached = SettingsService.GetSettingString(key);
            if (string.IsNullOrEmpty(cached))
                return (string.Empty, DateTime.MinValue);
            try
            {
                using var doc = JsonDocument.Parse(cached);
                var root = doc.RootElement;
                string token = root.GetProperty("token").GetString() ?? "";
                string expiryStr = root.GetProperty("expiry").GetString() ?? "";
                if (!string.IsNullOrEmpty(token) && DateTime.TryParse(expiryStr, out var expiry))
                {
                    if (DateTime.Now.AddMinutes(5) < expiry)
                        return (token, expiry);
                }
            }
            catch { }
            return (string.Empty, DateTime.MinValue);
        }

        private static void WriteTokenToCache(string token, DateTime expiry)
        {
            string key = GetTokenCacheKey();
            try
            {
                var data = new { token, expiry = expiry.ToString("o") };
                SettingsService.SetSettingString(key, JsonSerializer.Serialize(data));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GraphApiService] Lỗi ghi token cache: {ex.Message}");
            }
        }

        private async Task<string> AcquireTokenAsync()
        {
            var (cachedToken, cachedExpiry) = ReadTokenFromCache();
            if (!string.IsNullOrEmpty(cachedToken) && DateTime.Now.AddMinutes(5) < cachedExpiry)
                return cachedToken;

            var (admin, _) = SettingsService.LoadSettings();
            string tenantId = admin.TenantId;
            string clientId = admin.ClientId;

            if (string.IsNullOrEmpty(clientId))
                throw new InvalidOperationException("Chưa cấu hình Client ID. Vào Settings → Admin để thiết lập.");

            string authority = $"https://login.microsoftonline.com/{tenantId}";

            if (_app == null || _app.AppConfig.ClientId != clientId || _currentAuthority != authority)
            {
                _app = PublicClientApplicationBuilder.Create(clientId)
                    .WithAuthority(authority)
                    .WithRedirectUri("http://localhost")
                    .Build();

                _currentAuthority = authority;
                BindTokenCache(_app.UserTokenCache);
            }

            var accounts = await _app.GetAccountsAsync();

            AuthenticationResult result;
            try
            {
                result = await _app.AcquireTokenSilent(Scopes, accounts.FirstOrDefault())
                    .ExecuteAsync();
            }
            catch (MsalUiRequiredException)
            {
                result = await _app.AcquireTokenInteractive(Scopes)
                    .WithPrompt(Prompt.SelectAccount)
                    .WithParentActivityOrWindow(_parentWindowHandle)
                    .ExecuteAsync();
            }

            WriteTokenToCache(result.AccessToken, result.ExpiresOn.DateTime);
            return result.AccessToken;
        }

        public async Task<HttpClient> GetAuthenticatedClientForDriveAsync()
        {
            string token = await AcquireTokenAsync();
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return _httpClient;
        }

        private async Task<HttpClient> GetAuthenticatedClientAsync()
        {
            string token = await AcquireTokenAsync();
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return _httpClient;
        }

        private static string UrlToSharingToken(string url)
        {
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(url);
            string base64 = Convert.ToBase64String(bytes);
            return "u!" + base64.Replace('+', '-').Replace('/', '_').TrimEnd('=');
        }

        private async Task<DriveInfoCache> ResolveDriveInfoFromUrlAsync(string url)
        {
            if (_driveCache.TryGetValue(url, out var cached))
                return cached;

            string sharingToken = UrlToSharingToken(url);
            var client = await GetAuthenticatedClientAsync();
            string requestUrl = $"https://graph.microsoft.com/v1.0/shares/{sharingToken}/driveItem?$select=id,parentReference";
            var response = await client.GetAsync(requestUrl);
            response.EnsureSuccessStatusCode();

            string json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string itemId = root.GetProperty("id").GetString() ?? "";
            string driveId = "";
            if (root.TryGetProperty("parentReference", out var parentRef))
            {
                driveId = parentRef.GetProperty("driveId").GetString() ?? "";
            }

            var info = new DriveInfoCache { DriveId = driveId, RootFolderId = itemId };
            _driveCache[url] = info;
            return info;
        }

        private async Task<DriveInfoCache> GetDriveInfoAsync(bool isPrivate)
        {
            string? url = isPrivate ? ConfigLoader.PrivateFolderUrl : ConfigLoader.SharedFolderUrl;
            if (string.IsNullOrEmpty(url))
                throw new InvalidOperationException(isPrivate
                    ? "Chưa cấu hình Private Folder URL cho task mật. Vào Settings → Admin để thiết lập."
                    : "Chưa cấu hình Shared Folder URL cho task thường. Vào Settings → Admin để thiết lập.");
            return await ResolveDriveInfoFromUrlAsync(url);
        }

        public async Task<List<PermissionInfo>> ListPermissionsAsync(string taskFolder, int year, bool isPrivate = false, string? targetUser = null)
        {
            var driveInfo = await GetDriveInfoAsync(isPrivate);
            string driveId = driveInfo.DriveId;
            string rootFolderId = driveInfo.RootFolderId;
            var client = await GetAuthenticatedClientAsync();

            string path = BuildPath(taskFolder, year, isPrivate, targetUser);
            string url = $"https://graph.microsoft.com/v1.0/drives/{driveId}/items/{rootFolderId}:/{path}:/permissions";

            var response = await client.GetAsync(url);
            response.EnsureSuccessStatusCode();

            string json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var permissions = new List<PermissionInfo>();

            if (doc.RootElement.TryGetProperty("value", out var valueEl))
            {
                foreach (var perm in valueEl.EnumerateArray())
                {
                    string id = perm.GetProperty("id").GetString() ?? "";
                    string role = "read";
                    if (perm.TryGetProperty("roles", out var rolesEl) && rolesEl.GetArrayLength() > 0)
                        role = rolesEl[0].GetString() ?? "read";

                    string email = "";
                    string displayName = "";
                    if (perm.TryGetProperty("grantedTo", out var grantedEl) &&
                        grantedEl.TryGetProperty("user", out var userEl))
                    {
                        email = userEl.TryGetProperty("email", out var emailEl) ? emailEl.GetString() ?? "" : "";
                        displayName = userEl.TryGetProperty("displayName", out var nameEl) ? nameEl.GetString() ?? "" : "";
                    }
                    else if (perm.TryGetProperty("grantedToIdentities", out var identitiesEl) &&
                             identitiesEl.GetArrayLength() > 0)
                    {
                        var first = identitiesEl[0];
                        if (first.TryGetProperty("user", out var idUserEl))
                        {
                            email = idUserEl.TryGetProperty("email", out var emailEl) ? emailEl.GetString() ?? "" : "";
                            displayName = idUserEl.TryGetProperty("displayName", out var nameEl) ? nameEl.GetString() ?? "" : "";
                        }
                    }

                    if (string.IsNullOrEmpty(email) && !string.IsNullOrEmpty(id))
                        email = DecodePermissionId(id) ?? "";

                    permissions.Add(new PermissionInfo
                    {
                        Id = id,
                        Email = email,
                        DisplayName = displayName,
                        Role = role
                    });
                }
            }

            return permissions;
        }

        public async Task<bool> InviteUserAsync(string taskFolder, int year, string email, string role, bool isPrivate = false, string? targetUser = null)
        {
            var driveInfo = await GetDriveInfoAsync(isPrivate);
            string driveId = driveInfo.DriveId;
            string rootFolderId = driveInfo.RootFolderId;
            var client = await GetAuthenticatedClientAsync();

            string path = BuildPath(taskFolder, year, isPrivate, targetUser);
            string url = $"https://graph.microsoft.com/v1.0/drives/{driveId}/items/{rootFolderId}:/{path}:/invite";

            var body = new
            {
                recipients = new[]
                {
                    new { email = email }
                },
                message = "Mời bạn truy cập hồ sơ thẩm định trên OneDrive.",
                requireSignIn = true,
                sendInvitation = false,
                roles = new[] { role }
            };

            string bodyJson = JsonSerializer.Serialize(body);
            var content = new StringContent(bodyJson, System.Text.Encoding.UTF8, "application/json");

            var response = await client.PostAsync(url, content);
            return response.IsSuccessStatusCode;
        }

        public async Task<bool> RevokePermissionAsync(string taskFolder, int year, string permissionId, bool isPrivate = false, string? targetUser = null)
        {
            var driveInfo = await GetDriveInfoAsync(isPrivate);
            string driveId = driveInfo.DriveId;
            string rootFolderId = driveInfo.RootFolderId;
            var client = await GetAuthenticatedClientAsync();

            string path = BuildPath(taskFolder, year, isPrivate, targetUser);
            string itemUrl = $"https://graph.microsoft.com/v1.0/drives/{driveId}/items/{rootFolderId}:/{path}";

            var itemResponse = await client.GetAsync(itemUrl);
            itemResponse.EnsureSuccessStatusCode();
            string itemJson = await itemResponse.Content.ReadAsStringAsync();
            using var itemDoc = JsonDocument.Parse(itemJson);
            string itemId = itemDoc.RootElement.GetProperty("id").GetString() ?? "";

            if (string.IsNullOrEmpty(itemId)) return false;

            string permUrl = $"https://graph.microsoft.com/v1.0/drives/{driveId}/items/{itemId}/permissions/{permissionId}";
            var deleteResponse = await client.DeleteAsync(permUrl);
            return deleteResponse.IsSuccessStatusCode;
        }

        public async Task<(List<ActivityModel> Activities, string NextDeltaLink)> GetRecentDriveItemsAsync(string? deltaLink = null)
        {
            var activities = new List<ActivityModel>();
            string nextDeltaLink = "";

            try
            {
                var client = await GetAuthenticatedClientAsync();
                string requestUrl;

                if (!string.IsNullOrEmpty(deltaLink))
                {
                    requestUrl = deltaLink;
                }
                else
                {
                    var driveInfo = await GetDriveInfoAsync(false);
                    requestUrl = $"https://graph.microsoft.com/v1.0/drives/{driveInfo.DriveId}/items/{driveInfo.RootFolderId}/delta";
                }

                int pageCount = 0;
                while (!string.IsNullOrEmpty(requestUrl) && pageCount < 15) // Giới hạn tối đa 15 trang để tránh lặp vô hạn
                {
                    pageCount++;
                    System.Diagnostics.Debug.WriteLine($"[GraphApiService] Calling Delta Query page {pageCount}: {requestUrl}");
                    WriteDiagnosticLog($"Calling Delta Query page {pageCount}: {requestUrl}");
                    
                    var response = await client.GetAsync(requestUrl);
                    
                    if (response.StatusCode == System.Net.HttpStatusCode.Gone)
                    {
                        System.Diagnostics.Debug.WriteLine("[GraphApiService] Delta link is gone/expired, restarting sync.");
                        WriteDiagnosticLog("Delta link is gone/expired, restarting sync.");
                        return (activities, "");
                    }

                    WriteDiagnosticLog($"Delta Query page {pageCount} HTTP status: {response.StatusCode}");
                    response.EnsureSuccessStatusCode();
                    string json = await response.Content.ReadAsStringAsync();
                    using var doc = JsonDocument.Parse(json);
                    var root = doc.RootElement;

                    if (root.TryGetProperty("value", out var valueList) && valueList.ValueKind == JsonValueKind.Array)
                    {
                        WriteDiagnosticLog($"Delta Query page {pageCount} returned {valueList.GetArrayLength()} value items.");
                        foreach (var item in valueList.EnumerateArray())
                        {
                            string debugName = item.TryGetProperty("name", out var nProp) ? nProp.GetString() ?? "" : "";
                            bool isFile = item.TryGetProperty("file", out _);
                            bool isFolder = item.TryGetProperty("folder", out _);
                            System.Diagnostics.Debug.WriteLine($"[GraphApiService] Delta item parsed: name='{debugName}', isFile={isFile}, isFolder={isFolder}");
                            WriteDiagnosticLog($"Delta item raw: '{debugName}' (isFile={isFile}, isFolder={isFolder})");

                            if (isFile && !string.IsNullOrEmpty(debugName))
                            {
                                string fileName = debugName;
                                if (fileName.EndsWith(".json")) continue;

                                string id = item.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? "" : "";
                                
                                // Demo Mode: Tự động phân chia xoay vòng tác giả (Kiệt, Chi, Hoàng, Hiếu) dựa trên Hash ID tệp tin
                                 string[] demoNames = new[] { "Nguyễn Huỳnh Tuấn Kiệt", "Nguyễn Văn Chi", "Bùi Huy Hoàng", "Nguyễn Anh Hiếu" };
                                 string[] demoInitials = new[] { "NK", "NC", "BH", "AH" };
                                 int hash = 0;
                                 if (!string.IsNullOrEmpty(id))
                                 {
                                     foreach (char c in id) hash += c;
                                 }
                                 int index = Math.Abs(hash) % demoNames.Length;
                                 
                                 string modifierName = demoNames[index];
                                 string initials = demoInitials[index];

                                 // Tối ưu hóa thời gian: Lấy thời gian lớn nhất giữa ngày tạo (upload) và ngày sửa đổi
                                 DateTime modTime = DateTime.Now;
                                 DateTime parsedCreate = DateTime.MinValue;
                                 DateTime parsedMod = DateTime.MinValue;

                                 if (item.TryGetProperty("createdDateTime", out var createProp) && 
                                     DateTime.TryParse(createProp.GetString(), out var cDate))
                                 {
                                     parsedCreate = cDate.ToLocalTime();
                                 }
                                 if (item.TryGetProperty("lastModifiedDateTime", out var dateProp) && 
                                     DateTime.TryParse(dateProp.GetString(), out var mDate))
                                 {
                                     parsedMod = mDate.ToLocalTime();
                                 }

                                 if (parsedCreate != DateTime.MinValue || parsedMod != DateTime.MinValue)
                                 {
                                     modTime = parsedCreate > parsedMod ? parsedCreate : parsedMod;
                                     System.Diagnostics.Debug.WriteLine($"[GraphApiService] Calculated Event Time: {modTime} (Create: {parsedCreate}, Mod: {parsedMod}) for file '{fileName}'");
                                 }
                                 WriteDiagnosticLog($"Processing file: '{fileName}', ID: '{id}', Created: '{parsedCreate}', Modified: '{parsedMod}', FinalTime: '{modTime}'");

                                string folderName = "";
                                string relativePath = "";
                                if (item.TryGetProperty("parentReference", out var parentEl))
                                {
                                    if (parentEl.TryGetProperty("name", out var pNameProp))
                                    {
                                        folderName = pNameProp.GetString() ?? "";
                                    }
                                    if (parentEl.TryGetProperty("path", out var pathProp))
                                    {
                                        string fullPathString = pathProp.GetString() ?? "";
                                        int idx = fullPathString.IndexOf("root:/", StringComparison.OrdinalIgnoreCase);
                                        if (idx >= 0)
                                        {
                                            relativePath = Uri.UnescapeDataString(fullPathString.Substring(idx + 6));
                                        }
                                        else
                                        {
                                            idx = fullPathString.IndexOf("root:", StringComparison.OrdinalIgnoreCase);
                                            if (idx >= 0)
                                            {
                                                relativePath = Uri.UnescapeDataString(fullPathString.Substring(idx + 5));
                                            }
                                        }

                                        if (!string.IsNullOrEmpty(relativePath))
                                        {
                                            string normalizedPath = relativePath.Replace('\\', '/');
                                            string[] segments = normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
                                            int yearIndex = -1;
                                            for (int i = 0; i < segments.Length; i++)
                                            {
                                                if (segments[i].StartsWith("Năm ", StringComparison.OrdinalIgnoreCase))
                                                {
                                                    yearIndex = i;
                                                    break;
                                                }
                                            }
                                            if (yearIndex >= 0 && yearIndex + 1 < segments.Length)
                                            {
                                                string nextSegment = segments[yearIndex + 1];
                                                bool isPrivateUserFolder = false;
                                                foreach (var pName in ConfigLoader.AllPrivateNames)
                                                {
                                                    if (string.Equals(nextSegment, pName, StringComparison.OrdinalIgnoreCase))
                                                    {
                                                        isPrivateUserFolder = true;
                                                        break;
                                                    }
                                                }
                                                if (isPrivateUserFolder && yearIndex + 2 < segments.Length)
                                                {
                                                    folderName = segments[yearIndex + 2];
                                                }
                                                else
                                                {
                                                    folderName = nextSegment;
                                                }
                                            }
                                        }
                                    }
                                }

                                string actionDesc = string.IsNullOrEmpty(folderName) 
                                    ? $"đã cập nhật tệp tin \"{fileName}\""
                                    : $"đã cập nhật tệp tin \"{fileName}\" trong thư mục \"{folderName}\"";

                                activities.Add(new ActivityModel
                                {
                                    Id = id,
                                    UserName = modifierName,
                                    UserAvatar = initials,
                                    ActionDescription = actionDesc,
                                    Timestamp = modTime,
                                    FolderName = folderName,
                                    RelativePath = relativePath
                                });
                            }
                        }
                    }

                    if (root.TryGetProperty("@odata.deltaLink", out var deltaLinkProp))
                    {
                        nextDeltaLink = deltaLinkProp.GetString() ?? "";
                        requestUrl = ""; // Hoàn thành full sync, có deltaLink cho các lần gọi sau
                    }
                    else if (root.TryGetProperty("@odata.nextLink", out var nextLinkProp))
                    {
                        requestUrl = nextLinkProp.GetString() ?? "";
                        nextDeltaLink = requestUrl; // Lưu nextLink để nếu giữa chừng lỗi thì gọi tiếp
                    }
                    else
                    {
                        requestUrl = "";
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GraphApiService] Lỗi delta query: {ex.Message}");
                WriteDiagnosticLog($"Lỗi delta query: {ex.Message}");
            }

            return (activities, nextDeltaLink);
        }

        public static void WriteDiagnosticLog(string message)
        {
            try
            {
                string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskApp_WinUI3");
                if (!System.IO.Directory.Exists(dir))
                {
                    System.IO.Directory.CreateDirectory(dir);
                }
                string path = System.IO.Path.Combine(dir, "diagnostic.log");
                System.IO.File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
            }
            catch {}
        }

        private static string BuildPath(string taskFolder, int year, bool isPrivate, string? targetUser)
        {
            if (isPrivate && !string.IsNullOrEmpty(targetUser))
            {
                string? privateName = ConfigLoader.GetPrivateNameForUser(targetUser);
                if (!string.IsNullOrEmpty(privateName))
                    return $"Năm {year}/{privateName}/{taskFolder}";
            }
            return $"Năm {year}/{taskFolder}";
        }

        private static string? DecodePermissionId(string permissionId)
        {
            if (string.IsNullOrEmpty(permissionId)) return null;
            try
            {
                int padding = (4 - (permissionId.Length % 4)) % 4;
                string padded = permissionId + new string('=', padding);
                byte[] decoded = Convert.FromBase64String(padded);
                string text = Encoding.UTF8.GetString(decoded);
                var match = Regex.Match(text, @"membership\|(.+?)(?:$|\|)");
                if (!match.Success) return null;
                string result = match.Groups[1].Value;
                if (result.Contains('@')) return result;
                string? email = ConfigLoader.GetEmailForUser(result);
                if (!string.IsNullOrEmpty(email)) return email;
                string prefix = result switch
                {
                    "hieuna_3" => "hieuna",
                    _ => result
                };
                return $"{prefix}.vinhtan4tpp@evn.com.vn";
            }
            catch
            {
                return null;
            }
        }
    }
}
