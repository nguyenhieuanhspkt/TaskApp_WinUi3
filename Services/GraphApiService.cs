using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Identity.Client;
using TaskApp_WinUI3.Helpers;


namespace TaskApp_WinUI3.Services
{
    public class GraphFolderItem
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;
    }

    public class GraphFolderResponse
    {
        [JsonPropertyName("value")]
        public List<GraphFolderItem> Value { get; set; } = [];
    }

    public class GraphItem
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("folder")]
        public object? Folder { get; set; }

        [JsonPropertyName("file")]
        public object? File { get; set; }
    }

    public class GraphResponse<T>
    {
        [JsonPropertyName("value")]
        public List<T> Value { get; set; } = [];
    }

    public class GraphApiService
    {
        private readonly HttpClient _httpClient;
        private static IPublicClientApplication? _pca;
        private static readonly object FileLock = new();
        private static readonly string CacheFilePath = Path.Combine(GetLocalFolder(), "msal_cache.bin");

        private static string GetLocalFolder()
        {
            try
            {
                return Windows.Storage.ApplicationData.Current.LocalFolder.Path;
            }
            catch (InvalidOperationException)
            {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string path = Path.Combine(localAppData, "TaskApp_WinUI3");
                if (!Directory.Exists(path))
                {
                    Directory.CreateDirectory(path);
                }
                return path;
            }
        }

        public GraphApiService()
        {
            _httpClient = new HttpClient();
        }

        /// <summary>
        /// Khởi tạo và đăng ký Token Cache cho PublicClientApplication
        /// </summary>
        private void InitializePublicClient(string clientId, string tenantId)
        {
            if (_pca == null)
            {
                var authority = $"https://login.microsoftonline.com/{tenantId}";
                
                _pca = PublicClientApplicationBuilder.Create(clientId)
                    .WithAuthority(authority)
                    .WithRedirectUri("http://localhost")
                    .Build();

                // Đăng ký lưu cache Token xuống file để đăng nhập 1 lần dùng mãi mãi
                _pca.UserTokenCache.SetBeforeAccess(BeforeAccessNotification);
                _pca.UserTokenCache.SetAfterAccess(AfterAccessNotification);
            }
        }

        private void BeforeAccessNotification(TokenCacheNotificationArgs args)
        {
            lock (FileLock)
            {
                args.TokenCache.DeserializeMsalV3(File.Exists(CacheFilePath) ? File.ReadAllBytes(CacheFilePath) : null);
            }
        }

        private void AfterAccessNotification(TokenCacheNotificationArgs args)
        {
            if (args.HasStateChanged)
            {
                lock (FileLock)
                {
                    File.WriteAllBytes(CacheFilePath, args.TokenCache.SerializeMsalV3());
                }
            }
        }

        /// <summary>
        /// Lấy Access Token bằng cách Đăng nhập tương tác (Interactive) hoặc Đăng nhập ngầm (Silent)
        /// </summary>
        public async Task<string> GetAccessTokenAsync(string tenantId, string clientId, IntPtr parentWindowHandle, bool bypassCache = false)
        {
            if (string.IsNullOrEmpty(tenantId) || string.IsNullOrEmpty(clientId))
            {
                throw new ArgumentException("Thông số Tenant ID và Client ID không được trống.");
            }

            // 1. Khởi tạo MSAL Public Client
            InitializePublicClient(clientId, tenantId);

            if (_pca == null)
            {
                throw new Exception("Không thể khởi tạo bộ xác thực PublicClientApplication.");
            }

            var scopes = new[] { "Files.ReadWrite", "User.Read" };

            // 2. Thử lấy token từ Cache ngầm (Silent)
            if (!bypassCache)
            {
                try
                {
                    var accounts = await _pca.GetAccountsAsync();
                    var (_, userSettings) = SettingsService.LoadSettings();
                    string targetEmail = userSettings.UserEmail;

                    var account = accounts.FirstOrDefault(a => string.Equals(a.Username, targetEmail, StringComparison.OrdinalIgnoreCase));
                    if (account == null && !string.IsNullOrEmpty(ConfigLoader.CurrentUser))
                    {
                        account = accounts.FirstOrDefault(a => a.Username.StartsWith(ConfigLoader.CurrentUser, StringComparison.OrdinalIgnoreCase));
                    }

                    if (account != null)
                    {
                        System.Diagnostics.Debug.WriteLine($"[GraphApiService] Đang thử lấy Token ngầm cho tài khoản: {account.Username}...");
                        var silentResult = await _pca.AcquireTokenSilent(scopes, account)
                            .ExecuteAsync();
                        
                        // Lưu lại cache token cho các dịch vụ khác sử dụng nếu cần
                        SettingsService.SaveTokenCache(silentResult.AccessToken, silentResult.ExpiresOn.DateTime);
                        
                        return silentResult.AccessToken;
                    }
                }
                catch (MsalUiRequiredException ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[GraphApiService] Cần đăng nhập lại: {ex.Message}");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[GraphApiService] Lỗi lấy token ngầm: {ex.Message}");
                }
            }

            // 3. Đăng nhập tương tác qua Popup Microsoft (Interactive)
            System.Diagnostics.Debug.WriteLine("[GraphApiService] Hiển thị cửa sổ đăng nhập tương tác Microsoft...");
            
            var interactiveBuilder = _pca.AcquireTokenInteractive(scopes)
                .WithPrompt(Prompt.SelectAccount);

            // Bắt buộc đính kèm Window Handle trên WinUI 3 để popup hiển thị đúng cửa sổ cha
            if (parentWindowHandle != IntPtr.Zero)
            {
                interactiveBuilder = interactiveBuilder.WithParentActivityOrWindow(parentWindowHandle);
            }

            var interactiveResult = await interactiveBuilder.ExecuteAsync();

            // Lưu lại cache token
            SettingsService.SaveTokenCache(interactiveResult.AccessToken, interactiveResult.ExpiresOn.DateTime);

            System.Diagnostics.Debug.WriteLine($"[GraphApiService] Đăng nhập thành công cho user: {interactiveResult.Account.Username}");
            return interactiveResult.AccessToken;
        }

        /// <summary>
        /// Quét các thư mục con trong OneDrive/Sharepoint Root Folder ID
        /// </summary>
        public async Task<List<GraphFolderItem>> GetChildFoldersAsync(string accessToken, string driveId, string rootFolderId)
        {
            if (string.IsNullOrEmpty(accessToken))
            {
                throw new ArgumentNullException(nameof(accessToken), "Access Token không được trống.");
            }
            if (string.IsNullOrEmpty(driveId))
            {
                throw new ArgumentNullException(nameof(driveId), "Drive ID không được trống.");
            }
            if (string.IsNullOrEmpty(rootFolderId))
            {
                throw new ArgumentNullException(nameof(rootFolderId), "Root Folder ID không được trống.");
            }

            string url = $"https://graph.microsoft.com/v1.0/drives/{driveId}/items/{rootFolderId}/children?$filter=folder ne null";

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

            var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                string errorContent = await response.Content.ReadAsStringAsync();
                throw new Exception($"Quét thư mục Graph API thất bại với mã {response.StatusCode}: {errorContent}");
            }

            var responseStream = await response.Content.ReadAsStreamAsync();
            var folderResponse = await JsonSerializer.DeserializeAsync<GraphFolderResponse>(responseStream);

            return folderResponse?.Value ?? new List<GraphFolderItem>();
        }

        /// <summary>
        /// Phân giải URL chia sẻ hoặc xem online của OneDrive thành Drive ID và Folder ID (Root Folder ID)
        /// </summary>
        public async Task<(string driveId, string rootFolderId, string folderName)> ResolveSharingUrlAsync(string accessToken, string sharingUrl)
        {
            if (string.IsNullOrEmpty(accessToken))
            {
                throw new ArgumentNullException(nameof(accessToken), "Access Token không được trống.");
            }
            if (string.IsNullOrEmpty(sharingUrl))
            {
                throw new ArgumentNullException(nameof(sharingUrl), "Đường dẫn chia sẻ không được trống.");
            }

            // Mã hóa Base64url URL chia sẻ theo chuẩn Microsoft Graph API
            byte[] urlBytes = System.Text.Encoding.UTF8.GetBytes(sharingUrl);
            string base64Str = Convert.ToBase64String(urlBytes);
            string encodedToken = "u!" + base64Str.TrimEnd('=').Replace('/', '_').Replace('+', '-');

            string url = $"https://graph.microsoft.com/v1.0/shares/{encodedToken}/driveItem";

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

            var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                string errorContent = await response.Content.ReadAsStringAsync();
                throw new Exception($"Không thể phân giải đường dẫn OneDrive. Mã lỗi {response.StatusCode}: {errorContent}");
            }

            using var responseStream = await response.Content.ReadAsStreamAsync();
            using var jsonDoc = await JsonDocument.ParseAsync(responseStream);
            var root = jsonDoc.RootElement;

            string id = root.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? string.Empty : string.Empty;
            string driveId = string.Empty;
            if (root.TryGetProperty("parentReference", out var parentRef))
            {
                driveId = parentRef.TryGetProperty("driveId", out var driveIdProp) ? driveIdProp.GetString() ?? string.Empty : string.Empty;
            }
            string name = root.TryGetProperty("name", out var nameProp) ? nameProp.GetString() ?? string.Empty : string.Empty;

            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(driveId))
            {
                throw new Exception("Không tìm thấy thông tin Drive ID hoặc Folder ID trong phản hồi OneDrive.");
            }

            return (driveId, id, name);
        }

        /// <summary>
        /// Thử lấy Access Token ngầm (Silent) hoàn toàn không có tương tác người dùng
        /// </summary>
        public async Task<string?> GetAccessTokenSilentAsync(string tenantId, string clientId)
        {
            if (string.IsNullOrEmpty(tenantId) || string.IsNullOrEmpty(clientId))
            {
                return null;
            }

            // 1. Thử lấy từ cache nhanh trong LocalSettings trước
            string cachedToken = SettingsService.GetCachedToken();
            if (!string.IsNullOrEmpty(cachedToken))
            {
                return cachedToken;
            }

            // 2. Thử gọi MSAL Silent
            try
            {
                InitializePublicClient(clientId, tenantId);
                if (_pca != null)
                {
                    var accounts = await _pca.GetAccountsAsync();
                    var (_, userSettings) = SettingsService.LoadSettings();
                    string targetEmail = userSettings.UserEmail;

                    var account = accounts.FirstOrDefault(a => string.Equals(a.Username, targetEmail, StringComparison.OrdinalIgnoreCase));
                    if (account == null && !string.IsNullOrEmpty(ConfigLoader.CurrentUser))
                    {
                        account = accounts.FirstOrDefault(a => a.Username.StartsWith(ConfigLoader.CurrentUser, StringComparison.OrdinalIgnoreCase));
                    }

                    if (account != null)
                    {
                        var scopes = new[] { "Files.ReadWrite", "User.Read" };
                        var silentResult = await _pca.AcquireTokenSilent(scopes, account).ExecuteAsync();
                        SettingsService.SaveTokenCache(silentResult.AccessToken, silentResult.ExpiresOn.DateTime);
                        return silentResult.AccessToken;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GraphApiService] Không thể lấy token ngầm: {ex.Message}");
            }

            return null;
        }

        /// <summary>
        /// Lấy Admin Access Token — ưu tiên từ admin cache, fallback MSAL silent.
        /// Dùng cho proxy tạo folder Cloud thay cho user thường.
        /// </summary>
        public async Task<string?> GetAdminAccessTokenSilentAsync(string tenantId, string clientId)
        {
            string cachedToken = SettingsService.GetAdminCachedToken();
            if (!string.IsNullOrEmpty(cachedToken))
                return cachedToken;

            try
            {
                InitializePublicClient(clientId, tenantId);
                if (_pca == null) return null;

                var accounts = await _pca.GetAccountsAsync();
                if (accounts.Count() == 0) return null;

                var scopes = new[] { "Files.ReadWrite", "User.Read" };

                // Thử từng account trong MSAL cache, lấy token của account đầu tiên còn sống
                foreach (var account in accounts)
                {
                    try
                    {
                        var silentResult = await _pca.AcquireTokenSilent(scopes, account).ExecuteAsync();
                        // Lưu admin token có thời hạn 30 phút (ngắn để tránh dùng token hết hạn)
                        SettingsService.SaveAdminTokenCache(silentResult.AccessToken, silentResult.ExpiresOn.DateTime);

                        string username = account.Username ?? "unknown";
                        System.Diagnostics.Debug.WriteLine($"[GraphApiService] Đã lấy admin token từ account: {username}, hết hạn: {silentResult.ExpiresOn:HH:mm}");
                        return silentResult.AccessToken;
                    }
                    catch (MsalUiRequiredException)
                    {
                        // Account này cần login lại, thử account tiếp
                        System.Diagnostics.Debug.WriteLine($"[GraphApiService] Account {account.Username} cần login lại, bỏ qua...");
                        continue;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GraphApiService] Không thể lấy admin token ngầm: {ex.Message}");
            }

            return null;
        }

        /// <summary>
        /// Lấy toàn bộ items con (cả file và folder) của một thư mục qua Graph API
        /// </summary>
        public async Task<List<GraphItem>> GetChildrenAsync(string accessToken, string driveId, string parentItemId)
        {
            if (string.IsNullOrEmpty(accessToken) || string.IsNullOrEmpty(driveId) || string.IsNullOrEmpty(parentItemId))
            {
                return [];
            }

            string url = $"https://graph.microsoft.com/v1.0/drives/{driveId}/items/{parentItemId}/children";

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    string errorContent = await response.Content.ReadAsStringAsync();
                    System.Diagnostics.Debug.WriteLine($"[GraphApiService] GetChildrenAsync thất bại cho {parentItemId}: {response.StatusCode} - {errorContent}");
                    return [];
                }

                var responseStream = await response.Content.ReadAsStreamAsync();
                var result = await JsonSerializer.DeserializeAsync<GraphResponse<GraphItem>>(responseStream);
                return result?.Value ?? [];
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GraphApiService] Ngoại lệ GetChildrenAsync cho {parentItemId}: {ex.Message}");
                return [];
            }
        }

        /// <summary>
        /// Tìm ID của file theo đường dẫn tương đối từ Root Folder bằng cách duyệt qua từng cấp thư mục
        /// Cách này giúp tránh lỗi unicode normalization và lỗi phân giải đường dẫn chuỗi của MS Graph API.
        /// </summary>
        public async Task<string?> ResolveFileIdByPathAsync(string accessToken, string driveId, string rootFolderId, string relativePath)
        {
            string currentParentId = rootFolderId;
            var segments = relativePath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);

            for (int i = 0; i < segments.Length; i++)
            {
                string targetSegment = segments[i].Normalize(System.Text.NormalizationForm.FormC);
                var children = await GetChildrenAsync(accessToken, driveId, currentParentId);
                
                GraphItem? match = null;
                foreach (var child in children)
                {
                    string childName = child.Name.Normalize(System.Text.NormalizationForm.FormC);
                    if (string.Equals(childName, targetSegment, StringComparison.OrdinalIgnoreCase))
                    {
                        match = child;
                        break;
                    }
                }

                if (match == null)
                {
                    System.Diagnostics.Debug.WriteLine($"[GraphApiService] Không tìm thấy segment '{segments[i]}' dưới ID {currentParentId}");
                    return null;
                }

                if (i == segments.Length - 1)
                {
                    // Segment cuối cùng phải là file
                    if (match.File != null)
                    {
                        return match.Id;
                    }
                    System.Diagnostics.Debug.WriteLine($"[GraphApiService] Segment cuối '{segments[i]}' không phải là file.");
                    return null;
                }
                else
                {
                    // Các segment trung gian phải là folder
                    if (match.Folder != null)
                    {
                        currentParentId = match.Id;
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine($"[GraphApiService] Segment trung gian '{segments[i]}' không phải là thư mục.");
                        return null;
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// Tải nội dung tệp tin bằng ID trực tiếp
        /// </summary>
        public async Task<string?> GetFileContentByIdAsync(string accessToken, string driveId, string fileId)
        {
            if (string.IsNullOrEmpty(accessToken) || string.IsNullOrEmpty(driveId) || string.IsNullOrEmpty(fileId))
            {
                return null;
            }

            string url = $"https://graph.microsoft.com/v1.0/drives/{driveId}/items/{fileId}/content";

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    string errorContent = await response.Content.ReadAsStringAsync();
                    System.Diagnostics.Debug.WriteLine($"[GraphApiService] Lỗi tải file ID {fileId}: {response.StatusCode} - {errorContent}");
                    return null;
                }

                return await response.Content.ReadAsStringAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GraphApiService] Ngoại lệ tải file ID {fileId}: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Tải nội dung file từ OneDrive qua Graph API theo đường dẫn tương đối từ Root Folder
        /// (Đã cải tiến: Duyệt cấp độ thư mục và chuẩn hóa Unicode để tránh lỗi 404)
        /// </summary>
        public async Task<string?> GetFileContentAsync(string accessToken, string driveId, string rootFolderId, string relativePath)
        {
            try
            {
                string? fileId = await ResolveFileIdByPathAsync(accessToken, driveId, rootFolderId, relativePath);
                if (string.IsNullOrEmpty(fileId))
                {
                    System.Diagnostics.Debug.WriteLine($"[GraphApiService] Không tìm thấy File ID cho đường dẫn: {relativePath}");
                    return null;
                }

                return await GetFileContentByIdAsync(accessToken, driveId, fileId);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GraphApiService] Ngoại lệ tải file {relativePath}: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Tìm ID của thư mục "Năm {year}" dưới thư mục gốc.
        /// </summary>
        public async Task<string?> GetYearFolderIdAsync(string accessToken, string driveId, string rootFolderId, int year)
        {
            try
            {
                var childFolders = await GetChildFoldersAsync(accessToken, driveId, rootFolderId);
                string targetName = $"Năm {year}";
                var match = childFolders.FirstOrDefault(f => string.Equals(f.Name.Trim(), targetName, StringComparison.OrdinalIgnoreCase));
                return match?.Id;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GraphApiService] Lỗi GetYearFolderIdAsync cho năm {year}: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Tạo thư mục con mới dưới một thư mục cha trên Cloud.
        /// </summary>
        public async Task<string?> CreateCloudFolderAsync(string accessToken, string driveId, string parentFolderId, string folderName)
        {
            if (string.IsNullOrEmpty(parentFolderId) || string.IsNullOrEmpty(folderName))
            {
                return null;
            }

            string url = $"https://graph.microsoft.com/v1.0/drives/{driveId}/items/{parentFolderId}/children";

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
                
                // Tránh lỗi JSON format, chúng ta serialize thủ công để gửi key có dấu @
                string jsonString = "{\"name\":\"" + folderName + "\",\"folder\":{},\"@microsoft.graph.conflictBehavior\":\"rename\"}";
                request.Content = new StringContent(jsonString, System.Text.Encoding.UTF8, "application/json");

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    string errorContent = await response.Content.ReadAsStringAsync();
                    System.Diagnostics.Debug.WriteLine($"[GraphApiService] Lỗi tạo thư mục {folderName}: {response.StatusCode} - {errorContent}");
                    return null;
                }

                using var responseStream = await response.Content.ReadAsStreamAsync();
                using var jsonDoc = await JsonDocument.ParseAsync(responseStream);
                var root = jsonDoc.RootElement;
                return root.GetProperty("id").GetString();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GraphApiService] Ngoại lệ tạo thư mục {folderName}: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Gửi lời mời (invite) cho tài khoản email cụ thể vào thư mục để phân quyền (và tự động phá vỡ thừa kế).
        /// </summary>
        public async Task<bool> InviteUserToFolderAsync(string accessToken, string driveId, string folderItemId, string email, string role)
        {
            if (string.IsNullOrEmpty(folderItemId) || string.IsNullOrEmpty(email))
            {
                return false;
            }

            string url = $"https://graph.microsoft.com/v1.0/drives/{driveId}/items/{folderItemId}/invite";

            var payload = new
            {
                recipients = new[] { new { email = email } },
                roles = new[] { role },
                requireSignIn = true,
                sendInvitation = false
            };

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
                string jsonString = JsonSerializer.Serialize(payload);
                request.Content = new StringContent(jsonString, System.Text.Encoding.UTF8, "application/json");

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    string errorContent = await response.Content.ReadAsStringAsync();
                    System.Diagnostics.Debug.WriteLine($"[GraphApiService] Lỗi gửi lời mời đến {email}: {response.StatusCode} - {errorContent}");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GraphApiService] Ngoại lệ gửi lời mời đến {email}: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Lấy danh sách phân quyền của thư mục.
        /// Trả về danh sách các KeyValuePair với Key là PermissionId, Value là Email của user đó.
        /// </summary>
        public async Task<List<KeyValuePair<string, string>>> GetFolderPermissionsAsync(string accessToken, string driveId, string folderItemId)
        {
            var result = new List<KeyValuePair<string, string>>();
            if (string.IsNullOrEmpty(folderItemId))
            {
                return result;
            }

            string url = $"https://graph.microsoft.com/v1.0/drives/{driveId}/items/{folderItemId}/permissions";

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    string errorContent = await response.Content.ReadAsStringAsync();
                    System.Diagnostics.Debug.WriteLine($"[GraphApiService] Lỗi lấy danh sách quyền thư mục {folderItemId}: {response.StatusCode} - {errorContent}");
                    return result;
                }

                using var responseStream = await response.Content.ReadAsStreamAsync();
                using var jsonDoc = await JsonDocument.ParseAsync(responseStream);
                var root = jsonDoc.RootElement;
                if (root.TryGetProperty("value", out var valueProp))
                {
                    foreach (var perm in valueProp.EnumerateArray())
                    {
                        string permId = perm.GetProperty("id").GetString() ?? string.Empty;
                        
                        // Lấy email của người được gán quyền
                        string email = string.Empty;
                        if (perm.TryGetProperty("grantedTo", out var grantedToProp))
                        {
                            if (grantedToProp.TryGetProperty("user", out var userProp))
                            {
                                if (userProp.TryGetProperty("email", out var emailProp))
                                {
                                    email = emailProp.GetString() ?? string.Empty;
                                }
                                else if (userProp.TryGetProperty("userPrincipalName", out var upnProp))
                                {
                                    email = upnProp.GetString() ?? string.Empty;
                                }
                            }
                        }

                        if (!string.IsNullOrEmpty(permId) && !string.IsNullOrEmpty(email))
                        {
                            result.Add(new KeyValuePair<string, string>(permId, email));
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GraphApiService] Ngoại lệ lấy danh sách quyền thư mục {folderItemId}: {ex.Message}");
            }

            return result;
        }

        /// <summary>
        /// Xóa phân quyền cụ thể của thư mục.
        /// </summary>
        public async Task<bool> DeleteFolderPermissionAsync(string accessToken, string driveId, string folderItemId, string permissionId)
        {
            if (string.IsNullOrEmpty(folderItemId) || string.IsNullOrEmpty(permissionId))
            {
                return false;
            }

            string url = $"https://graph.microsoft.com/v1.0/drives/{driveId}/items/{folderItemId}/permissions/{permissionId}";

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Delete, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    string errorContent = await response.Content.ReadAsStringAsync();
                    System.Diagnostics.Debug.WriteLine($"[GraphApiService] Lỗi xóa quyền {permissionId} trên folder {folderItemId}: {response.StatusCode} - {errorContent}");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GraphApiService] Ngoại lệ xóa quyền {permissionId} trên folder {folderItemId}: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Xóa toàn bộ phân quyền của thư mục (dùng khi xóa folder).
        /// </summary>
        public async Task<bool> RemoveFolderPermissionsAsync(string accessToken, string driveId, string folderItemId)
        {
            var perms = await GetFolderPermissionsAsync(accessToken, driveId, folderItemId);
            bool allOk = true;
            foreach (var perm in perms)
            {
                bool ok = await DeleteFolderPermissionAsync(accessToken, driveId, folderItemId, perm.Key);
                if (!ok) allOk = false;
            }
            return allOk;
        }

        /// <summary>
        /// Tìm ID của thư mục con có tên cụ thể dưới một thư mục cha.
        /// </summary>
        public async Task<string?> FindFolderIdByNameAsync(string accessToken, string driveId, string parentFolderId, string folderName)
        {
            if (string.IsNullOrEmpty(parentFolderId) || string.IsNullOrEmpty(folderName))
            {
                return null;
            }

            try
            {
                var childFolders = await GetChildFoldersAsync(accessToken, driveId, parentFolderId);
                var match = childFolders.FirstOrDefault(f => string.Equals(f.Name.Trim(), folderName.Trim(), StringComparison.OrdinalIgnoreCase));
                return match?.Id;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GraphApiService] Lỗi FindFolderIdByNameAsync cho {folderName}: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Đổi tên thư mục trên Cloud (gửi PATCH /items/{itemId}).
        /// </summary>
        public async Task<bool> RenameCloudFolderAsync(string accessToken, string driveId, string folderItemId, string newName)
        {
            if (string.IsNullOrEmpty(folderItemId) || string.IsNullOrEmpty(newName))
            {
                return false;
            }

            string url = $"https://graph.microsoft.com/v1.0/drives/{driveId}/items/{folderItemId}";

            var payload = new
            {
                name = newName
            };

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Patch, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
                string jsonString = JsonSerializer.Serialize(payload);
                request.Content = new StringContent(jsonString, System.Text.Encoding.UTF8, "application/json");

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    string errorContent = await response.Content.ReadAsStringAsync();
                    System.Diagnostics.Debug.WriteLine($"[GraphApiService] Lỗi đổi tên thư mục sang {newName}: {response.StatusCode} - {errorContent}");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GraphApiService] Ngoại lệ đổi tên thư mục sang {newName}: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Lấy email của người tạo/chủ sở hữu của thư mục chỉ định.
        /// </summary>
        public async Task<string?> GetFolderOwnerEmailAsync(string accessToken, string driveId, string folderItemId)
        {
            if (string.IsNullOrEmpty(folderItemId))
            {
                return null;
            }

            string url = $"https://graph.microsoft.com/v1.0/drives/{driveId}/items/{folderItemId}";

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    return null;
                }

                using var responseStream = await response.Content.ReadAsStreamAsync();
                using var jsonDoc = await JsonDocument.ParseAsync(responseStream);
                var root = jsonDoc.RootElement;
                if (root.TryGetProperty("createdBy", out var createdByProp))
                {
                    if (createdByProp.TryGetProperty("user", out var userProp))
                    {
                        if (userProp.TryGetProperty("email", out var emailProp))
                        {
                            return emailProp.GetString();
                        }
                        else if (userProp.TryGetProperty("userPrincipalName", out var upnProp))
                        {
                            return upnProp.GetString();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GraphApiService] Lỗi lấy email chủ sở hữu thư mục {folderItemId}: {ex.Message}");
            }

            return null;
        }

        /// <summary>
        /// Lấy email của chủ sở hữu ổ đĩa chỉ định.
        /// </summary>
        public async Task<string?> GetDriveOwnerEmailAsync(string accessToken, string driveId)
        {
            if (string.IsNullOrEmpty(driveId))
            {
                return null;
            }

            string url = $"https://graph.microsoft.com/v1.0/drives/{driveId}";

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    return null;
                }

                using var responseStream = await response.Content.ReadAsStreamAsync();
                using var jsonDoc = await JsonDocument.ParseAsync(responseStream);
                var root = jsonDoc.RootElement;
                if (root.TryGetProperty("owner", out var ownerProp))
                {
                    if (ownerProp.TryGetProperty("user", out var userProp))
                    {
                        if (userProp.TryGetProperty("email", out var emailProp))
                        {
                            return emailProp.GetString();
                        }
                        else if (userProp.TryGetProperty("userPrincipalName", out var upnProp))
                        {
                            return upnProp.GetString();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GraphApiService] Lỗi lấy email chủ sở hữu drive {driveId}: {ex.Message}");
            }

            return null;
        }

        /// <summary>
        /// Lấy ID lớn nhất của folder "Thẩm định {id}" dưới Năm {year} trên Cloud qua Graph API.
        /// </summary>
        public async Task<int> GetMaxPhysicalIdCloudAsync(string accessToken, string driveId, string rootFolderId, int year)
        {
            string? yearFolderId = await GetYearFolderIdAsync(accessToken, driveId, rootFolderId, year);
            if (string.IsNullOrEmpty(yearFolderId)) return 0;

            var children = await GetChildrenAsync(accessToken, driveId, yearFolderId);
            int maxId = 0;
            foreach (var child in children)
            {
                var match = Regex.Match(child.Name, @"Thẩm định (\d+)");
                if (match.Success)
                {
                    int id = int.Parse(match.Groups[1].Value);
                    if (id > maxId) maxId = id;
                }
            }
            return maxId;
        }
    }
}
