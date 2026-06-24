using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.Identity.Client;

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

    public class GraphApiService
    {
        private readonly HttpClient _httpClient;
        private static IPublicClientApplication? _pca;
        private static readonly object FileLock = new();
        private static readonly string CacheFilePath = Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, "msal_cache.bin");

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

            var scopes = new[] { "https://graph.microsoft.com/.default" };

            // 2. Thử lấy token từ Cache ngầm (Silent)
            if (!bypassCache)
            {
                try
                {
                    var accounts = await _pca.GetAccountsAsync();
                    var account = accounts.FirstOrDefault();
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
    }
}
