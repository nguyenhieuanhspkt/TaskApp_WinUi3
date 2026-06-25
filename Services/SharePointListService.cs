using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public class SharePointListService
    {
        private readonly HttpClient _httpClient;

        public SharePointListService()
        {
            _httpClient = new HttpClient();
        }

        /// <summary>
        /// Phân tích URL OneDrive/SharePoint để lấy Hostname và Relative Path
        /// </summary>
        public static (string hostname, string relativePath) ParseSharePointUrl(string url)
        {
            try
            {
                var uri = new Uri(url);
                string hostname = uri.Host;
                string path = uri.AbsolutePath;

                var segments = path.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                
                int index = -1;
                for (int i = 0; i < segments.Length; i++)
                {
                    if (segments[i].Equals("personal", StringComparison.OrdinalIgnoreCase) ||
                        segments[i].Equals("sites", StringComparison.OrdinalIgnoreCase) ||
                        segments[i].Equals("teams", StringComparison.OrdinalIgnoreCase))
                    {
                        index = i;
                        break;
                    }
                }

                if (index != -1 && index + 1 < segments.Length)
                {
                    string relPath = $"/{segments[index]}/{segments[index + 1]}";
                    return (hostname, relPath);
                }

                return (hostname, path);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SharePointListService] Lỗi phân tích URL SharePoint: {ex.Message}");
                return (string.Empty, string.Empty);
            }
        }

        /// <summary>
        /// Phân giải Site ID từ URL SharePoint thông qua Graph API
        /// </summary>
        public async Task<string?> GetSiteIdAsync(string accessToken, string sharepointUrl)
        {
            var (hostname, relativePath) = ParseSharePointUrl(sharepointUrl);
            if (string.IsNullOrEmpty(hostname) || string.IsNullOrEmpty(relativePath))
            {
                return null;
            }

            string url = $"https://graph.microsoft.com/v1.0/sites/{hostname}:{relativePath}";

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    string errorContent = await response.Content.ReadAsStringAsync();
                    System.Diagnostics.Debug.WriteLine($"[SharePointListService] GetSiteIdAsync thất bại: {response.StatusCode} - {errorContent}");
                    return null;
                }

                using var responseStream = await response.Content.ReadAsStreamAsync();
                using var jsonDoc = await JsonDocument.ParseAsync(responseStream);
                var root = jsonDoc.RootElement;
                return root.GetProperty("id").GetString();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SharePointListService] Ngoại lệ GetSiteIdAsync: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Lấy ID của List theo tên. Nếu chưa tồn tại, tự động tạo mới cùng cấu trúc cột
        /// </summary>
        public async Task<string?> GetOrCreateListAsync(string accessToken, string siteId, string listName)
        {
            if (string.IsNullOrEmpty(siteId) || string.IsNullOrEmpty(listName))
            {
                return null;
            }

            // 1. Kiểm tra xem List đã tồn tại chưa
            string getUrl = $"https://graph.microsoft.com/v1.0/sites/{siteId}/lists";
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, getUrl);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

                var response = await _httpClient.SendAsync(request);
                if (response.IsSuccessStatusCode)
                {
                    using var responseStream = await response.Content.ReadAsStreamAsync();
                    using var jsonDoc = await JsonDocument.ParseAsync(responseStream);
                    var root = jsonDoc.RootElement;
                    if (root.TryGetProperty("value", out var valueProp))
                    {
                        foreach (var list in valueProp.EnumerateArray())
                        {
                            string displayName = list.GetProperty("displayName").GetString() ?? string.Empty;
                            if (string.Equals(displayName, listName, StringComparison.OrdinalIgnoreCase))
                            {
                                return list.GetProperty("id").GetString();
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SharePointListService] Lỗi kiểm tra tồn tại List: {ex.Message}");
            }

            // 2. Tạo List mới nếu chưa có (Auto-Provisioning)
            System.Diagnostics.Debug.WriteLine($"[SharePointListService] Không tìm thấy List '{listName}'. Đang tự động tạo mới...");
            
            var payload = new
            {
                displayName = listName,
                columns = new object[]
                {
                    new { name = "task_id", text = new { } },
                    new { name = "year", number = new { } },
                    new { name = "folder", text = new { } },
                    new { name = "group_id", text = new { } },
                    new { name = "category", text = new { } },
                    new { name = "status", text = new { } },
                    new { name = "author", text = new { } },
                    new { name = "start_date", text = new { } },
                    new { name = "due_date", text = new { } },
                    new { name = "deadline", text = new { } },
                    new { name = "pending_reason", text = new { allowMultipleLines = true } },
                    new { name = "history", text = new { allowMultipleLines = true } },
                    new { name = "final_report", text = new { allowMultipleLines = true } }
                },
                list = new { template = "genericList" }
            };

            string postUrl = $"https://graph.microsoft.com/v1.0/sites/{siteId}/lists";
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, postUrl);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
                string jsonString = JsonSerializer.Serialize(payload);
                request.Content = new StringContent(jsonString, System.Text.Encoding.UTF8, "application/json");

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    string errorContent = await response.Content.ReadAsStringAsync();
                    throw new Exception($"Tạo List thất bại: {response.StatusCode} - {errorContent}");
                }

                using var responseStream = await response.Content.ReadAsStreamAsync();
                using var jsonDoc = await JsonDocument.ParseAsync(responseStream);
                var root = jsonDoc.RootElement;
                string newListId = root.GetProperty("id").GetString() ?? string.Empty;
                System.Diagnostics.Debug.WriteLine($"[SharePointListService] Đã tạo thành công List '{listName}' với ID: {newListId}");
                return newListId;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SharePointListService] Lỗi tạo List: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Lấy toàn bộ danh sách hồ sơ từ Microsoft Lists
        /// </summary>
        public async Task<List<TaskItem>?> GetListItemsAsync(string accessToken, string siteId, string listId)
        {
            if (string.IsNullOrEmpty(siteId) || string.IsNullOrEmpty(listId))
            {
                return null;
            }

            var tasks = new List<TaskItem>();
            // Tải tối đa 1000 items và expand lấy toàn bộ cột tuỳ biến
            string url = $"https://graph.microsoft.com/v1.0/sites/{siteId}/lists/{listId}/items?expand=fields&$top=1000";

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    string errorContent = await response.Content.ReadAsStringAsync();
                    System.Diagnostics.Debug.WriteLine($"[SharePointListService] GetListItemsAsync thất bại: {response.StatusCode} - {errorContent}");
                    return null;
                }

                using var responseStream = await response.Content.ReadAsStreamAsync();
                using var jsonDoc = await JsonDocument.ParseAsync(responseStream);
                var root = jsonDoc.RootElement;
                if (root.TryGetProperty("value", out var valueProp))
                {
                    foreach (var item in valueProp.EnumerateArray())
                    {
                        string sharepointItemId = item.GetProperty("id").GetString() ?? string.Empty;
                        if (item.TryGetProperty("fields", out var fields))
                        {
                            var task = ParseFieldsToTaskItem(fields, sharepointItemId);
                            if (task != null)
                            {
                                tasks.Add(task);
                            }
                        }
                    }
                }
                return tasks;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SharePointListService] Lỗi GetListItemsAsync: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Thêm dòng mới vào Microsoft Lists đại diện cho 1 TaskItem
        /// </summary>
        public async Task<string?> AddListItemAsync(string accessToken, string siteId, string listId, TaskItem item)
        {
            if (string.IsNullOrEmpty(siteId) || string.IsNullOrEmpty(listId) || item == null)
            {
                return null;
            }

            string url = $"https://graph.microsoft.com/v1.0/sites/{siteId}/lists/{listId}/items";

            var fields = new Dictionary<string, object>
            {
                { "Title", item.Title },
                { "task_id", item.Id },
                { "year", item.Year },
                { "folder", item.Folder },
                { "group_id", item.GroupId },
                { "category", item.Category },
                { "status", item.Status },
                { "author", item.Author },
                { "start_date", item.StartDate },
                { "due_date", item.DueDate },
                { "deadline", item.Deadline },
                { "pending_reason", item.PendingReason },
                { "history", JsonSerializer.Serialize(item.History) },
                { "final_report", JsonSerializer.Serialize(item.FinalReport) }
            };

            var payload = new { fields = fields };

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
                    System.Diagnostics.Debug.WriteLine($"[SharePointListService] AddListItemAsync thất bại: {response.StatusCode} - {errorContent}");
                    return null;
                }

                using var responseStream = await response.Content.ReadAsStreamAsync();
                using var jsonDoc = await JsonDocument.ParseAsync(responseStream);
                var root = jsonDoc.RootElement;
                return root.GetProperty("id").GetString();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SharePointListService] Lỗi AddListItemAsync: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Cập nhật các cột của dòng trong Microsoft Lists theo ID dòng
        /// </summary>
        public async Task<bool> UpdateListItemAsync(string accessToken, string siteId, string listId, string itemId, TaskItem item)
        {
            if (string.IsNullOrEmpty(siteId) || string.IsNullOrEmpty(listId) || string.IsNullOrEmpty(itemId) || item == null)
            {
                return false;
            }

            string url = $"https://graph.microsoft.com/v1.0/sites/{siteId}/lists/{listId}/items/{itemId}/fields";

            var fields = new Dictionary<string, object>
            {
                { "Title", item.Title },
                { "task_id", item.Id },
                { "year", item.Year },
                { "folder", item.Folder },
                { "group_id", item.GroupId },
                { "category", item.Category },
                { "status", item.Status },
                { "author", item.Author },
                { "start_date", item.StartDate },
                { "due_date", item.DueDate },
                { "deadline", item.Deadline },
                { "pending_reason", item.PendingReason },
                { "history", JsonSerializer.Serialize(item.History) },
                { "final_report", JsonSerializer.Serialize(item.FinalReport) }
            };

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Patch, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
                string jsonString = JsonSerializer.Serialize(fields);
                request.Content = new StringContent(jsonString, System.Text.Encoding.UTF8, "application/json");

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    string errorContent = await response.Content.ReadAsStringAsync();
                    System.Diagnostics.Debug.WriteLine($"[SharePointListService] UpdateListItemAsync thất bại: {response.StatusCode} - {errorContent}");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SharePointListService] Lỗi UpdateListItemAsync: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Xóa dòng ra khỏi Microsoft Lists
        /// </summary>
        public async Task<bool> DeleteListItemAsync(string accessToken, string siteId, string listId, string itemId)
        {
            if (string.IsNullOrEmpty(siteId) || string.IsNullOrEmpty(listId) || string.IsNullOrEmpty(itemId))
            {
                return false;
            }

            string url = $"https://graph.microsoft.com/v1.0/sites/{siteId}/lists/{listId}/items/{itemId}";

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Delete, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    string errorContent = await response.Content.ReadAsStringAsync();
                    System.Diagnostics.Debug.WriteLine($"[SharePointListService] DeleteListItemAsync thất bại: {response.StatusCode} - {errorContent}");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SharePointListService] Lỗi DeleteListItemAsync: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Giải mã Json fields của SharePoint thành đối tượng TaskItem
        /// </summary>
        private TaskItem? ParseFieldsToTaskItem(JsonElement fields, string sharepointItemId)
        {
            try
            {
                var task = new TaskItem
                {
                    SharePointItemId = sharepointItemId,
                    Title = fields.TryGetProperty("Title", out var titleProp) ? titleProp.GetString() ?? string.Empty : string.Empty,
                    Folder = fields.TryGetProperty("folder", out var folderProp) ? folderProp.GetString() ?? string.Empty : string.Empty,
                    GroupId = fields.TryGetProperty("group_id", out var groupIdProp) ? groupIdProp.GetString() ?? string.Empty : string.Empty,
                    Category = fields.TryGetProperty("category", out var categoryProp) ? categoryProp.GetString() ?? string.Empty : string.Empty,
                    Status = fields.TryGetProperty("status", out var statusProp) ? statusProp.GetString() ?? string.Empty : string.Empty,
                    Author = fields.TryGetProperty("author", out var authorProp) ? authorProp.GetString() ?? string.Empty : string.Empty,
                    StartDate = fields.TryGetProperty("start_date", out var startDateProp) ? startDateProp.GetString() ?? string.Empty : string.Empty,
                    DueDate = fields.TryGetProperty("due_date", out var dueDateProp) ? dueDateProp.GetString() ?? string.Empty : string.Empty,
                    Deadline = fields.TryGetProperty("deadline", out var deadlineProp) ? deadlineProp.GetString() ?? string.Empty : string.Empty,
                    PendingReason = fields.TryGetProperty("pending_reason", out var pendingReasonProp) ? pendingReasonProp.GetString() ?? string.Empty : string.Empty
                };

                // Id (task_id)
                if (fields.TryGetProperty("task_id", out var idProp))
                {
                    if (idProp.ValueKind == JsonValueKind.Number)
                    {
                        task.Id = idProp.GetInt32();
                    }
                    else if (idProp.ValueKind == JsonValueKind.String)
                    {
                        if (int.TryParse(idProp.GetString(), out int parsedId))
                        {
                            task.Id = parsedId;
                        }
                    }
                }

                // Dự phòng gán Id bằng SharePoint Item ID nếu Id bằng 0 (cho dòng mới tạo)
                if (task.Id == 0 && int.TryParse(sharepointItemId, out int spId))
                {
                    task.Id = spId;
                }

                // Year
                if (fields.TryGetProperty("year", out var yearProp))
                {
                    if (yearProp.ValueKind == JsonValueKind.Number)
                    {
                        task.Year = yearProp.GetInt32();
                    }
                    else if (yearProp.ValueKind == JsonValueKind.String)
                    {
                        if (int.TryParse(yearProp.GetString(), out int parsedYear))
                        {
                            task.Year = parsedYear;
                        }
                    }
                }

                // History (JSON string)
                if (fields.TryGetProperty("history", out var historyProp))
                {
                    string historyJson = historyProp.GetString() ?? string.Empty;
                    if (!string.IsNullOrEmpty(historyJson))
                    {
                        try
                        {
                            task.History = JsonSerializer.Deserialize<List<string>>(historyJson) ?? [];
                        }
                        catch { }
                    }
                }

                // FinalReport (JSON string)
                if (fields.TryGetProperty("final_report", out var finalReportProp))
                {
                    string finalReportJson = finalReportProp.GetString() ?? string.Empty;
                    if (!string.IsNullOrEmpty(finalReportJson))
                    {
                        try
                        {
                            task.FinalReport = JsonSerializer.Deserialize<Dictionary<string, string>>(finalReportJson) ?? [];
                        }
                        catch { }
                    }
                }

                return task;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SharePointListService] Lỗi ParseFieldsToTaskItem: {ex.Message}");
                return null;
            }
        }
    }
}
