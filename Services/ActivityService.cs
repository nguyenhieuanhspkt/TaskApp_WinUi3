using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public class ActivityService : IActivityService
    {
        private readonly HttpClient _httpClient;
        private string? _deltaLink = null;

        public ActivityService()
        {
            _httpClient = new HttpClient();
            _httpClient.Timeout = TimeSpan.FromSeconds(5); // timeout 5s for quick offline detection
        }

        public async Task<(List<ActivityModel> Activities, bool IsOffline)> GetRecentActivitiesAsync(
            string hostBaseUrl, 
            ApiMode mode, 
            GraphApiService? graphApiService = null)
        {
            // STANDALONE MODE (No LAN API server)
            if (mode == ApiMode.Standalone || string.IsNullOrEmpty(hostBaseUrl))
            {
                System.Diagnostics.Debug.WriteLine("[ActivityService] Standalone mode detected. Swapping to Microsoft Graph API Cloud channel...");
                
                if (graphApiService == null)
                {
                    System.Diagnostics.Debug.WriteLine("[ActivityService] GraphApiService is null. Cannot query cloud data. Fallback to Offline.");
                    return (new List<ActivityModel>(), true);
                }

                try
                {
                    System.Diagnostics.Debug.WriteLine($"[ActivityService] Calling Graph API Delta Query. Current DeltaLink exists: {!string.IsNullOrEmpty(_deltaLink)}");
                    var (cloudActivities, nextDeltaLink) = await graphApiService.GetRecentDriveItemsAsync(_deltaLink);
                    
                    // Save the delta link for incremental sync next time
                    _deltaLink = nextDeltaLink;
                    System.Diagnostics.Debug.WriteLine($"[ActivityService] Delta Query succeeded. Items fetched: {cloudActivities.Count}, Next DeltaLink: {nextDeltaLink}");

                    return (cloudActivities, false);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[ActivityService] Exception during Graph API Delta Query: {ex.Message}. Fallback to Offline.");
                    return (new List<ActivityModel>(), true);
                }
            }

            // LAN HOST/CLIENT MODE
            try
            {
                string url = $"{hostBaseUrl.TrimEnd('/')}/api/activities";
                System.Diagnostics.Debug.WriteLine($"[ActivityService] Calling LAN Endpoint: {url}");
                
                var response = await _httpClient.GetAsync(url);
                if (response.IsSuccessStatusCode)
                {
                    var list = await response.Content.ReadFromJsonAsync<List<ActivityModel>>();
                    System.Diagnostics.Debug.WriteLine($"[ActivityService] LAN Response OK. Activities count: {list?.Count ?? 0}");
                    return (list ?? new List<ActivityModel>(), false);
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"[ActivityService] LAN Server returned error code: {response.StatusCode}. Fallback to Offline.");
                    return (new List<ActivityModel>(), true);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ActivityService] LAN connection failed: {ex.Message}. Fallback to Offline.");
                return (new List<ActivityModel>(), true);
            }
        }

        public async Task<List<ActivityModel>> GetLocalActivitiesAsync(List<TaskItem> tasks)
        {
            var activities = new List<ActivityModel>();
            if (tasks == null || tasks.Count == 0) return activities;

            var limitDate = DateTime.Now.AddDays(-7);

            await Task.Run(() =>
            {
                foreach (var task in tasks)
                {
                    if (string.IsNullOrEmpty(task.CalculatedLocalPath) || !System.IO.Directory.Exists(task.CalculatedLocalPath))
                        continue;

                    try
                    {
                        string[] files = System.IO.Directory.GetFiles(task.CalculatedLocalPath, "*.*", System.IO.SearchOption.AllDirectories);
                        foreach (string file in files)
                        {
                            var fi = new System.IO.FileInfo(file);
                            if (fi.LastWriteTime >= limitDate)
                            {
                                string fileName = fi.Name;
                                if (fileName.EndsWith(".json") || 
                                    fileName.StartsWith("~$") || 
                                    string.Equals(fileName, "desktop.ini", StringComparison.OrdinalIgnoreCase) ||
                                    (fi.Attributes & System.IO.FileAttributes.Hidden) != 0 ||
                                    (fi.Attributes & System.IO.FileAttributes.System) != 0) 
                                    continue; // Bỏ qua file cấu hình, file ẩn, file hệ thống và file tạm ẩn của Word

                                string folderName = task.Folder;
                                string relativePath = "";
                                try
                                {
                                    // relativePath tương đối so với thư mục Năm {year} để đồng nhất với định dạng mây
                                    string taskParentDir = System.IO.Path.GetDirectoryName(task.CalculatedLocalPath) ?? "";
                                    relativePath = System.IO.Path.GetRelativePath(taskParentDir, file);
                                }
                                catch {}

                                string actionDesc = $"đã cập nhật tệp tin \"{fileName}\" trong thư mục \"{folderName}\"";

                                // Demo Mode: Phân bổ xoay vòng tác giả dựa trên mã băm của tên file
                                string[] demoNames = new[] { "Nguyễn Huỳnh Tuấn Kiệt", "Nguyễn Văn Chi", "Bùi Huy Hoàng", "Nguyễn Anh Hiếu" };
                                string[] demoInitials = new[] { "NK", "NC", "BH", "AH" };
                                int hash = 0;
                                foreach (char c in fileName) hash += c;
                                int index = Math.Abs(hash) % demoNames.Length;

                                activities.Add(new ActivityModel
                                {
                                    Id = fi.FullName, // ID là đường dẫn đầy đủ cục bộ
                                    UserName = demoNames[index],
                                    UserAvatar = demoInitials[index],
                                    ActionDescription = actionDesc,
                                    Timestamp = fi.LastWriteTime,
                                    FolderName = folderName,
                                    RelativePath = relativePath
                                });
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[ActivityService] Lỗi quét thư mục local {task.CalculatedLocalPath}: {ex.Message}");
                    }
                }
            });

            return activities;
        }
    }
}
